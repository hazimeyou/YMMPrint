using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using static YmmPrint.ToolProbe.VideoPdfControls;

namespace YmmPrint.ToolProbe;

// Opt-in, in-memory page list shared across output dialogs on this UI dispatcher.
// It owns staged images, never a VideoInfo, timeline, project or SDK frame buffer.
internal sealed class VideoPdfPages : UserControl
{
    private static readonly ConditionalWeakTable<Dispatcher, VideoPdfPages> Views = new();
    internal static VideoPdfPages Current => Views.GetValue(Dispatcher.CurrentDispatcher, static _ => new());
    internal PageBook Book { get; } = new();

    private readonly StackPanel editor = new();
    private readonly ListBox list = Named(new ListBox { Height = 194 }, "Pages", Texts.BookTitle);
    private readonly Image preview = new() { Width = 128, Height = 162 };
    private readonly TextBlock dpi = Label("");
    private readonly TextBlock count = Label("");
    private readonly TextBlock status = Label("");
    private readonly Button up = Named(ActionButton(Texts.Up), "Up", Texts.Up);
    private readonly Button down = Named(ActionButton(Texts.Down), "Down", Texts.Down);
    private readonly Button remove = Named(ActionButton(Texts.Remove), "Remove", Texts.Remove);
    private readonly Button clear = Named(ActionButton(Texts.Clear), "Clear", Texts.Clear);
    private readonly TextBox folder = Named(new TextBox(), "Directory", Texts.Folder);
    private readonly TextBox plan = Named(new TextBox
    {
        AcceptsReturn = true, MinLines = 3, MaxLines = 6,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    }, "Plan", Texts.Plan);
    private readonly ComboBox placement = Placement(PlacementMode.Fit);
    private readonly CheckBox ink = Option(Texts.Ink, "Ink", false);
    private readonly Button save = Named(ActionButton(Texts.SaveParts), "SaveParts", Texts.SaveParts);
    private readonly Button cancel = Named(ActionButton(Texts.Cancel), "StopParts", Texts.Cancel);
    private Window? window;
    private CancellationTokenSource? saving;
    private readonly SemaphoreSlim previewSlot = new(1);
    private int previewId;
    private bool cleaning;

    private VideoPdfPages()
    {
        var body = new StackPanel { Margin = new Thickness(14) };
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        body.Children.Add(editor);
        count.FontWeight = FontWeights.SemiBold;
        editor.Children.Add(count);
        editor.Children.Add(Label(Texts.BookHelp));
        var pageRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var detail = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        detail.Children.Add(preview);
        detail.Children.Add(dpi);
        DockPanel.SetDock(detail, Dock.Right);
        pageRow.Children.Add(detail);
        pageRow.Children.Add(list);
        editor.Children.Add(pageRow);
        var controls = new WrapPanel();
        foreach (var button in new[] { up, down, remove, clear }) controls.Children.Add(button);
        editor.Children.Add(controls);
        list.SelectionChanged += (_, _) => SelectionChanged();
        IsVisibleChanged += (_, _) => SelectionChanged();
        up.Click += (_, _) => Move(-1);
        down.Click += (_, _) => Move(1);
        remove.Click += async (_, _) =>
        {
            int index = list.SelectedIndex;
            if (index < 0 || saving is not null) return;
            await EditAsync(() => { Book.Remove(index); return true; }, index);
        };
        clear.Click += async (_, _) =>
        {
            long confirmed = Book.Revision;
            if (saving is not null || (Book.Count > 0 && MessageBox.Show(Texts.ConfirmClear, Texts.BookTitle,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)) return;
            await EditAsync(() => Book.TryClear(confirmed), 0);
        };

        void Heading(string text) => editor.Children.Add(new TextBlock
        {
            Text = text, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 4)
        });
        Heading(Texts.BookSettings);
        editor.Children.Add(placement);
        ink.ToolTip = Texts.InkHelp;
        editor.Children.Add(ink);
        placement.SelectionChanged += (_, _) => UpdateDpi();

        Heading(Texts.Folder);
        var path = new DockPanel();
        var browse = ActionButton(Texts.Browse);
        DockPanel.SetDock(browse, Dock.Right);
        path.Children.Add(browse);
        folder.VerticalContentAlignment = VerticalAlignment.Center;
        path.Children.Add(folder);
        editor.Children.Add(path);
        browse.Click += (_, _) =>
        {
            try
            {
                var dialog = new OpenFolderDialog { Title = Texts.Folder };
                if (dialog.ShowDialog(window) == true) folder.Text = dialog.FolderName;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("YMMPrint folder: {0}", ex);
                status.Text = Texts.PickError;
            }
        };
        Heading(Texts.Plan);
        editor.Children.Add(Label(Texts.PlanHelp));
        editor.Children.Add(plan);
        var actions = new WrapPanel();
        actions.Children.Add(save);
        actions.Children.Add(cancel);
        body.Children.Add(actions);
        body.Children.Add(status);
        save.Click += async (_, _) => await SaveAsync();
        cancel.Click += (_, _) => saving?.Cancel();
        Refresh(0);
    }

    internal void Added(VideoPdfCapture capture, VideoPdfModel.Settings settings)
    {
        int start = Book.Count - capture.PageCount;
        if (start == 0)
        {
            folder.Text = Path.GetDirectoryName(capture.Destination)!;
            plan.Text = "*=" + Path.GetFileName(capture.Destination);
            placement.SelectedIndex = (int)settings.Placement;
            ink.IsChecked = settings.BlackInk == BlackInkMode.ExactBlackK100;
        }
        Refresh(start);
        Open();
    }

    internal void Open()
    {
        if (!VideoPdfWindows.CanShow) return;
        if (window is null)
        {
            var view = VideoPdfWindows.Create(Texts.BookTitle, this, 620, 760);
            view.Closing += (_, e) => { if ((cleaning || saving is not null) && !Dispatcher.HasShutdownStarted) e.Cancel = true; };
            view.Closed += (_, _) => window = null;
            window = view;
            try { view.Show(); }
            catch
            {
                window = null;
                view.Content = null;
                throw;
            }
        }
        else
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }
    }

    private async Task EditAsync(Func<bool> edit, int index)
    {
        if (cleaning || saving is not null) return;
        if (!VideoExportSession.TryBegin()) { status.Text = Texts.Busy; return; }
        cleaning = true;
        try
        {
            ++previewId;
            editor.IsEnabled = save.IsEnabled = false;
            status.Text = Texts.Clearing;
            bool changed = await Task.Run(edit);
            Refresh(index);
            if (!changed) status.Text = Texts.BookChanged;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("YMMPrint cleanup: {0}", ex);
            status.Text = Texts.Cleanup;
        }
        finally
        {
            cleaning = false;
            VideoExportSession.End();
            SetBusy(false);
            // Identical frame labels in two captures can keep the same SelectedIndex.
            // Always refresh the image after a removal, even if SelectionChanged didn't fire.
            SelectionChanged();
        }
    }

    private void Move(int direction)
    {
        int index = list.SelectedIndex;
        if (cleaning || saving is not null || index < 0 || (uint)(index + direction) >= (uint)Book.Count) return;
        Book.Move(index, direction);
        Refresh(index + direction);
    }

    private void Refresh(int index)
    {
        var total = Book.Count;
        var names = new string[total];
        for (var i = 0; i < total; i++)
        {
            var page = Book[i];
            names[i] = Messages.Format(Texts.PageRow, i + 1, page.Project, page.Frame);
        }
        count.Text = Messages.Format(Texts.Count, total);
        list.ItemsSource = names;
        list.SelectedIndex = Math.Min(index, total - 1);
        if (list.SelectedItem is not null) list.ScrollIntoView(list.SelectedItem);
        clear.IsEnabled = total > 0 || Book.HasResidue;
        clear.Content = total == 0 && Book.HasResidue ? Texts.RetryCleanup : Texts.Clear;
        status.Text = Book.HasResidue ? Texts.Cleanup : "";
        if (!cleaning) SetBusy(false);
    }

    private PlacementMode Mode => placement.SelectedIndex == 1 ? PlacementMode.Fill : PlacementMode.Fit;

    private void UpdateDpi()
    {
        dpi.Text = "";
        if (cleaning || (uint)list.SelectedIndex >= (uint)Book.Count) return;
        var item = Book[list.SelectedIndex];
        var geometry = PdfExport.CalculatePlacement(item.Width, item.Height,
            PdfExport.PageWidthPt, PdfExport.PageHeightPt, Mode);
        dpi.Text = Messages.Format(Texts.Dpi, 72 / geometry.ScalePtPerPx);
    }

    private async void SelectionChanged()
    {
        int index = list.SelectedIndex;
        var current = ++previewId;
        preview.Source = null;
        if (cleaning) return;
        remove.IsEnabled = index >= 0;
        up.IsEnabled = index > 0;
        down.IsEnabled = index >= 0 && index < Book.Count - 1;
        UpdateDpi();
        if (!IsVisible || (uint)index >= (uint)Book.Count) return;
        // Decode only the selected image. Never keep a file handle while editing or saving.
        await previewSlot.WaitAsync();
        try
        {
            if (previewId != current) return;
            var item = Book[index];
            var image = await Task.Run(() => Thumbnail(item));
            if (previewId == current) preview.Source = image;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("YMMPrint page preview: {0}", ex);
            if (previewId == current) dpi.Text = Texts.NoPreview;
        }
        finally { previewSlot.Release(); }
    }

    private static BitmapImage Thumbnail(PageEntry item)
    {
        using var file = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (!SHA256.HashData(file).AsSpan().SequenceEqual(item.Hash)) throw new InvalidDataException();
        file.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = file;
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (item.Width >= item.Height) image.DecodePixelWidth = Math.Min(item.Width, 320);
        else image.DecodePixelHeight = Math.Min(item.Height, 320);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void SetBusy(bool busy)
    {
        editor.IsEnabled = !busy;
        save.IsEnabled = !busy && Book.Count > 0;
        cancel.IsEnabled = busy;
        cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task SaveAsync()
    {
        if (cleaning || saving is not null || Book.Count == 0) return;
        if (!VideoExportSession.TryBegin()) { status.Text = Texts.Busy; return; }
        using var cts = new CancellationTokenSource();
        saving = cts;
        var saved = new List<string>();
        var warnings = new List<string>();
        try
        {
            SetBusy(true);
            status.Text = Texts.Saving;
            var directory = folder.Text;
            var ranges = plan.Text;
            var mode = Mode;
            var black = ink.IsChecked == true ? BlackInkMode.ExactBlackK100 : BlackInkMode.Rgb;
            Task<bool> Confirm(string path) => Dispatcher.InvokeAsync(() =>
            {
                // No owner (including shutdown or a headless host) means no approval.
                if (!VideoPdfWindows.CanShow || window is not { IsVisible: true })
                    throw new DestinationConflictException(new IOException());
                return MessageBox.Show(window, Messages.Format(Texts.BookReplace, path), Texts.BookTitle,
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
            }, DispatcherPriority.Normal, cts.Token).Task;
            await Task.Run(() => Book.SaveAsync(directory, ranges, mode, black, cts.Token, saved.Add, ex =>
            {
                warnings.Add(ex is PdfRecoveryException ? ex.Message : Texts.PdfCleanup);
                System.Diagnostics.Trace.TraceError("YMMPrint split cleanup: {0}", ex);
            }, Confirm), cts.Token);
            status.Text = Texts.Saved;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("YMMPrint split: {0}", ex);
            status.Text = ex switch
            {
                OperationCanceledException => Texts.Cancelled,
                PdfRecoveryException => ex.Message,
                DestinationConflictException => Texts.BookConflict,
                FormatException or ArgumentOutOfRangeException => Texts.PlanError,
                ArgumentException => Texts.NoDirectory,
                _ => Messages.StorageError(ex, Texts.SaveError)
            };
        }
        finally
        {
            saving = null;
            VideoExportSession.End();
            if (saved.Count != 0) status.Text += "\n" + Messages.Format(Texts.Completed, string.Join("\n", saved));
            foreach (var warning in warnings.Distinct()) status.Text += "\n" + warning;
            SetBusy(false);
            status.BringIntoView();
        }
    }
}
