using System.ComponentModel;
using System.Windows.Threading;
using YukkuriMovieMaker.Plugin.FileWriter;

namespace YmmPrint.ToolProbe;

// One model per VideoInfo. A result window is authorized for its own capture only.
internal sealed class VideoPdfModel : INotifyPropertyChanged
{
    internal readonly record struct Settings(string Input, PlacementMode Placement, BlackInkMode BlackInk,
        bool Manage = false, bool Automatic = true);
    internal readonly record struct PanelState(VideoPdfCapture? Capture, string Status,
        bool Editable, bool CanSave, bool CanDiscard, bool IsSaving, bool Manage = false);

    private readonly object sync = new();
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private object? activePanel;
    private string? project;
    private int length;
    private int expected;
    private Settings settings = new("0", PlacementMode.Fit, BlackInkMode.Rgb);
    private VideoPdfCapture? capture;
    private VideoPdfCapture? queued;
    private CancellationTokenSource? saving;
    private bool discarding;
    private string? message;
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed()
    {
        // A closing WPF dispatcher must not prevent returning or disposing the SDK writer.
        try { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty)); }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        { System.Diagnostics.Trace.TraceError("YMMPrint video notification: {0}", ex); }
    }

    internal Settings Bind(object panel, string projectName, int timelineLength)
    {
        dispatcher.VerifyAccess();
        Settings result;
        lock (sync)
        {
            activePanel = panel;
            length = timelineLength;
            if (project != projectName)
            {
                if (discarding || saving is not null || capture?.HasPending == true)
                    activePanel = null;
                else
                {
                    project = projectName;
                    capture = queued = null;
                    message = null;
                    settings = new("0", PlacementMode.Fit, BlackInkMode.Rgb);
                }
            }
            result = activePanel is null ? new("0", PlacementMode.Fit, BlackInkMode.Rgb) : settings;
        }
        Changed();
        return result;
    }

    internal void Configure(object panel, Settings value)
    {
        lock (sync)
            if (panel == activePanel && !discarding && saving is null && capture?.HasPending != true)
                settings = value;
    }

    private bool Authorized(object view) => view == activePanel || view == capture;

    internal PanelState Snapshot(object panel)
    {
        lock (sync)
        {
            if (!Authorized(panel))
                return new(null, Texts.WrongProject, false, false, false, false);
            if (discarding) return new(capture, Texts.Clearing, false, false, false, false, settings.Manage);
            var pending = capture?.HasPending == true;
            var busy = saving is not null;
            var status = message ?? capture?.Status ?? Texts.Guide;
            if (pending)
            {
                var target = capture!;
                if (target.CanSave && (expected <= 0 || target.Received != expected))
                    status = Messages.Format(Texts.PartialRange, target.Received, expected) + "\n" + status;
                if (target.CanSave && target.Replacing) status += "\n" + Texts.ConfirmReplace;
                var summary = settings.Manage ? Messages.Format(Texts.Count, target.PageCount) : target.Summary;
                status = $"{Messages.Format(Texts.Project, project ?? string.Empty)}\n{summary}\n{status}";
            }
            if (capture?.HasPdfResidue == true) status += "\n" + (capture.RecoveryWarning ?? Texts.PdfCleanup);
            return new(capture, status, !pending && !busy, !busy && capture?.CanSave == true,
                !busy && pending && capture!.IsClosed, busy, settings.Manage);
        }
    }

    internal IVideoFileWriter Start(string path, int width, int height)
    {
        VideoPdfWriter writer;
        lock (sync)
        {
            if (activePanel is null) throw new InvalidOperationException(Texts.WrongProject);
            if (discarding || saving is not null || capture?.HasPending == true)
                throw new InvalidOperationException(Texts.Pending);
            if (!VideoExportSession.TryBegin()) throw new InvalidOperationException(Texts.Busy);
            try
            {
                var target = new VideoPdfCapture(path, width, height, settings.Input, settings.Placement, settings.BlackInk, settings.Manage);
                capture = queued = target;
                expected = length; // Never infer a selected subrange from the timeline length.
                message = null;
                writer = new VideoPdfWriter(target, () => Closed(target));
            }
            catch { VideoExportSession.End(); throw; }
        }
        Changed();
        return writer;
    }

    private void Closed(VideoPdfCapture target)
    {
        Changed();
        // Dispose also runs on host cancellation. Do not block the SDK callback on the UI.
        if (!dispatcher.HasShutdownStarted)
            dispatcher.InvokeAsync(() => FinishAsync(target));
    }

    private async Task FinishAsync(VideoPdfCapture target)
    {
        try
        {
            bool automatic, manage;
            lock (sync)
            {
                if (target != capture || target != queued) return;
                automatic = settings.Automatic && !target.Replacing && activePanel is not null && target.CanSave
                    && expected > 0 && target.Received == expected;
                manage = settings.Manage;
            }
            if (!automatic || !manage) VideoPdfWindows.ShowResult(this, target);
            if (automatic)
            {
                lock (sync)
                    if (queued != target || activePanel is null) return;
                await SaveAsync(target, target);
                if (manage && Snapshot(target).CanSave) VideoPdfWindows.ShowResult(this, target);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("YMMPrint completion: {0}", ex);
            lock (sync)
                if (target == capture && target.CanSave) message = Texts.Reopen;
            Changed();
        }
    }

    internal async Task SaveAsync(object panel, VideoPdfCapture? target, bool replaceApproved = false)
    {
        using var cts = new CancellationTokenSource();
        bool started;
        lock (sync)
        {
            if (discarding || !Authorized(panel) || target is null || target != capture || !target.CanSave || saving is not null) return;
            // Never infer consent from the host path or the automatic-save preference.
            if (target.Replacing != replaceApproved) return;
            queued = null; // Never automatically retry a canceled or failed manual save.
            started = VideoExportSession.TryBegin();
            if (started)
            {
                saving = cts;
                message = Texts.Saving;
            }
            else message = Texts.Busy;
        }
        if (!started) { Changed(); return; }
        try
        {
            if (settings.Manage)
            {
                dispatcher.VerifyAccess();
                var pages = VideoPdfPages.Current;
                pages.Book.Append(target, project ?? string.Empty);
                // The page manager now owns all images, including any repeated references.
                lock (sync)
                {
                    capture = null;
                    message = Messages.Format(Texts.Added, target.PageCount, pages.Book.Count);
                }
                pages.Added(target, settings);
            }
            else
            {
                Changed();
                await Task.Run(() => target.Save(cts.Token, replaceApproved), cts.Token);
                lock (sync) message = null;
            }
        }
        catch (OperationCanceledException) { lock (sync) message = Texts.Cancelled; }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("YMMPrint save: {0}", ex);
            lock (sync) message = ex switch
            {
                PdfRecoveryException => Texts.SaveError,
                DestinationConflictException => target.Replacing ? Texts.ReplaceConflict : Texts.Collision,
                System.IO.IOException io when target.Replacing && (io.HResult & 0xffff) is 32 or 33 => Texts.ReplaceConflict,
                ArgumentOutOfRangeException when settings.Manage => Texts.BookLimit,
                _ when capture is null => Texts.OpenError,
                _ => Messages.StorageError(ex, Texts.SaveError)
            };
        }
        finally
        {
            lock (sync)
            {
                saving = null;
                VideoExportSession.End();
            }
            Changed();
        }
    }

    internal void CancelSave(object panel, VideoPdfCapture? target)
    {
        lock (sync)
            if (Authorized(panel) && target == capture) saving?.Cancel();
    }

    internal async Task DiscardAsync(object panel, VideoPdfCapture target, Func<bool> confirm)
    {
        lock (sync)
        {
            if (discarding || !Authorized(panel) || target != capture || saving is not null || !target.IsClosed) return;
            // A modal prompt can pump an already queued automatic save.
            queued = null;
            discarding = true;
        }
        try
        {
            if (target.CanSave && !confirm()) return;
            Changed();
            await Task.Run(target.Discard);
            lock (sync) message = null;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("YMMPrint discard: {0}", ex);
            lock (sync) message = Texts.Cleanup;
        }
        finally
        {
            lock (sync) discarding = false;
            Changed();
        }
    }
}
