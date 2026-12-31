using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace YmmPrint.ToolProbe;

internal sealed class DestinationConflictException(Exception cause) : IOException(Texts.Collision, cause);

// Holds only this export's copied PNGs. Closing the SDK writer is NOT success.
internal sealed class VideoPdfCapture
{
    private readonly object sync = new();
    // Serialize SDK callbacks and closing, without making panel snapshots wait for PNG encoding.
    // Always acquire writer before sync when both are needed.
    private readonly object writer = new();
    private readonly int width, height;
    private readonly bool manage;
    // Null means every delivered frame. Resolve the sequence only after the last write.
    private FrameSelection.Sequence? frames;
    private readonly Dictionary<int, string> images = new();
    // One digest per selected source frame, independent of repeat count.
    private readonly Dictionary<string, byte[]> imageHashes = new(StringComparer.Ordinal);
    private readonly string directory;
    private readonly PlacementMode placement;
    private readonly BlackInkMode blackInk;
    private long received;
    private enum State { Capturing, Ready, Saving, Saved, Failed, Discarded }
    private State state;
    private string? error;
    private string? cleanupError;
    private readonly PdfDestination output;
    internal string Destination => output.Path;
    internal bool Replacing => !manage && output.Exists;
    internal string? RecoveryWarning { get; private set; }
    private volatile bool hasPdfResidue;
    internal bool HasPdfResidue => hasPdfResidue;
    internal long Received { get { lock (sync) return received; } }
    internal int PageCount { get { lock (sync) return frames?.Length ?? (int)received; } }

    internal PageEntry PageAt(int index, string project)
    {
        lock (sync)
        {
            if (state != State.Ready) throw new InvalidOperationException(Texts.NotReady);
            var frame = frames![index];
            var path = images[frame];
            return new PageEntry(project, frame, path, imageHashes[path], width, height);
        }
    }

    internal string Summary => Messages.Format(Texts.Summary, PageCount, placement,
        blackInk == BlackInkMode.ExactBlackK100 ? Texts.On : Texts.Off)
        + "\n" + Messages.Format(Texts.Destination, Destination);
    internal bool IsClosed { get { lock (sync) return state != State.Capturing; } }
    internal bool IsSaving { get { lock (sync) return state == State.Saving; } }
    internal bool CanSave { get { lock (sync) return state == State.Ready; } }
    internal bool HasPending
    {
        get { lock (sync) return state is State.Capturing or State.Ready or State.Saving || cleanupError is not null; }
    }
    internal string Status
    {
        get
        {
            lock (sync)
            {
                var result = state switch
                {
                    State.Discarded => Texts.Discarded,
                    State.Saved => $"{Texts.Saved}\n{Destination}",
                    State.Failed => Messages.Format(Texts.Failed, error ?? Texts.Encode),
                    State.Saving => Texts.Saving,
                    State.Ready => Texts.Ready,
                    _ => Texts.Receiving
                };
                return cleanupError is null ? result : $"{result}\n{Texts.Cleanup}";
            }
        }
    }

    internal VideoPdfCapture(string destination, int width, int height, string input, PlacementMode placement, BlackInkMode blackInk, bool manage)
    {
        try { output = PdfOutputPolicy.Inspect(destination); }
        catch (ArgumentException ex) { throw new ArgumentException(Texts.InvalidPath, ex); }
        catch (DirectoryNotFoundException ex) { throw new DirectoryNotFoundException(Texts.NoDirectory, ex); }
        catch (PathTooLongException ex) { throw new PathTooLongException(Texts.InvalidPath, ex); }
        catch (UnauthorizedAccessException ex) { throw new UnauthorizedAccessException(Texts.Access, ex); }
        catch (IOException ex) { throw new IOException(Texts.Exists, ex); }
        if (width <= 0 || height <= 0 || (long)width * height > 32 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(width), Texts.ImageSize);
        try { frames = FrameSelection.ParseRequest(input); }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException)
        { throw new FormatException(Messages.FrameError(ex), ex); }
        this.manage = manage;
        if (manage && frames?.Length > PageBook.MaxPages)
            throw new ArgumentOutOfRangeException(nameof(input), Texts.BookLimit);
        this.width = width; this.height = height; this.placement = placement; this.blackInk = blackInk;
        try { directory = Directory.CreateTempSubdirectory("YMMPrint-Video-").FullName; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new IOException(Messages.StorageError(ex, Texts.Encode), ex); }
    }

    internal void WriteFrame(byte[] frame)
    {
        lock (writer)
        {
            lock (sync)
                if (state != State.Capturing || error is not null) throw new InvalidOperationException(Texts.Closed);
            try
            {
                if (frame.Length != checked(width * height * 4)) throw new InvalidDataException(Texts.FrameSize);
                long index;
                lock (sync) index = received++;
                if (manage && frames is null && index >= PageBook.MaxPages)
                    throw new InvalidDataException(Texts.BookLimit);
                if (index >= int.MaxValue) throw new InvalidDataException(Texts.FrameLimit);
                if (frames is not null && !frames.Contains((int)index)) return;
                // 4.57.0.1's CPU fallback packs rows of B8G8R8A8_UNORM, premultiplied.
                using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
                Marshal.Copy(frame, 0, bitmap.GetPixels(), frame.Length);
                // The pixmap borrows the owned bitmap only for this synchronous, lossless encode.
                using var image = bitmap.PeekPixels();
                using var data = image.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.Up, 3))
                    ?? throw new InvalidDataException(Texts.Encode);
                var file = Path.Combine(directory, $"frame-{index}.png");
                using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    images.Add((int)index, file); // Track partial writes for cleanup.
                    imageHashes.Add(file, SHA256.HashData(data.AsSpan()));
                    data.SaveTo(stream);
                }
            }
            catch (Exception ex)
            {
                var detail = ex is InvalidDataException ? ex.Message : Messages.StorageError(ex, Texts.Encode);
                lock (sync) error = detail;
                if (ex is IOException or UnauthorizedAccessException) throw new IOException(detail, ex);
                throw;
            }
        }
    }

    internal void CloseCapture()
    {
        lock (writer)
        lock (sync)
        {
            if (state != State.Capturing) return;
            if (frames is null && error is null && received > 0)
                frames = FrameSelection.All((int)received);
            if (frames is null || images.Count != frames.DistinctCount)
                error ??= Messages.Format(Texts.Incomplete, received);
            state = error is null ? State.Ready : State.Failed;
            if (state == State.Failed) TryCleanup();
            // Keep pending PNGs reachable for shutdown cleanup, never the host timeline.
            if (HasPending) AppDomain.CurrentDomain.ProcessExit += OnExit;
        }
    }

    private void OnExit(object? sender, EventArgs args)
    {
        lock (sync)
            if (state != State.Saving && HasPending) Discard();
    }

    internal void Save(CancellationToken token, bool replaceApproved)
    {
        lock (sync)
        {
            if (!CanSave) throw new InvalidOperationException(Texts.NotReady);
            state = State.Saving;
        }
        try
        {
            PdfExport.Write(frames!.MapPaths(frame => images[frame]), output, token,
                (_, _) => token.ThrowIfCancellationRequested(), cleanupFailure: ReportPdfCleanup,
                mode: placement, blackInk: blackInk, imageHashes: imageHashes, replaceApproved: replaceApproved);
        }
        catch (Exception ex)
        {
            if (ex is PdfRecoveryException) ReportPdfCleanup(ex);
            lock (sync) state = State.Ready;
            // The host fixes the path at capture time. Check for late collisions on the save worker.
            if (!Replacing && ex is IOException && (File.Exists(Destination) || Directory.Exists(Destination)))
                throw new DestinationConflictException(ex);
            throw;
        }
        lock (sync)
        {
            state = State.Saved;
            TryCleanup();
        }
    }

    private void ReportPdfCleanup(Exception error)
    {
        // The output may already be committed. Never turn this warning into a retry of the move.
        if (error is PdfRecoveryException) RecoveryWarning = error.Message;
        hasPdfResidue = true;
        System.Diagnostics.Trace.TraceError("YMMPrint intermediate PDF cleanup: {0}", error);
    }

    internal void Discard()
    {
        lock (sync)
        {
            if (state is State.Capturing or State.Saving)
                throw new InvalidOperationException(Texts.WaitDiscard);
            if (!HasPending) return;
            // A partial deletion must never leave the capture eligible to save.
            if (state == State.Ready) state = State.Discarded;
            TryCleanup();
        }
    }

    private void TryCleanup()
    {
        try
        {
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Staging directory is a reparse point");
            foreach (var file in images.Values) File.Delete(file);
            Directory.Delete(directory, false);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            // The staging directory was already removed.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            cleanupError = ex.Message;
            System.Diagnostics.Trace.TraceError("YMMPrint video staging cleanup: {0}", ex.Message);
            return;
        }
        images.Clear();
        imageHashes.Clear();
        cleanupError = null;
        AppDomain.CurrentDomain.ProcessExit -= OnExit;
    }
}
