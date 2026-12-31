using System.IO;
using PdfSharp.Pdf.IO;

namespace YmmPrint.ToolProbe;

internal enum PlacementMode { Fit, Fill }

internal static class PdfExport
{
    private const double Width = 188 * 72.0 / 25.4;
    private const double Height = 263 * 72.0 / 25.4;

    // Match Skia's MediaBox on its 1/7200-inch raster grid.
    internal static readonly double PageWidthPt = Math.Floor(Width * 100) / 100;
    internal static readonly double PageHeightPt = Math.Floor(Height * 100) / 100;

    internal readonly record struct Placement(double X, double Y, double Width, double Height, double ScalePtPerPx)
    {
        public double MarginXPt => Math.Max(X, 0);
        public double MarginYPt => Math.Max(Y, 0);
        public double CropXPx => Math.Max(-X / ScalePtPerPx, 0);
        public double CropYPx => Math.Max(-Y / ScalePtPerPx, 0);
    }

    internal static Placement Fit(int imageWidth, int imageHeight) =>
        CalculatePlacement(imageWidth, imageHeight, PageWidthPt, PageHeightPt, PlacementMode.Fit);

    internal static Placement CalculatePlacement(int imageWidth, int imageHeight, double pageWidthPt, double pageHeightPt, PlacementMode mode)
    {
        if (imageWidth <= 0) throw new ArgumentOutOfRangeException(nameof(imageWidth));
        if (imageHeight <= 0) throw new ArgumentOutOfRangeException(nameof(imageHeight));
        if (!IsDrawableSize(pageWidthPt)) throw new ArgumentOutOfRangeException(nameof(pageWidthPt));
        if (!IsDrawableSize(pageHeightPt)) throw new ArgumentOutOfRangeException(nameof(pageHeightPt));
        var scale = mode switch
        {
            PlacementMode.Fit => Math.Min(pageWidthPt / imageWidth, pageHeightPt / imageHeight),
            PlacementMode.Fill => Math.Max(pageWidthPt / imageWidth, pageHeightPt / imageHeight),
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        var width = imageWidth * scale;
        var height = imageHeight * scale;
        if (!IsDrawableSize(width) || !IsDrawableSize(height))
            throw new ArgumentOutOfRangeException(nameof(mode), "Placement exceeds drawable dimensions");
        var x = (pageWidthPt - width) / 2;
        var y = (pageHeightPt - height) / 2;
        // SKRect.Create adds width and height in single precision.
        if ((float)x + (float)width <= (float)x || (float)y + (float)height <= (float)y)
            throw new ArgumentOutOfRangeException(nameof(mode), "Placement collapses in drawing coordinates");
        return new Placement(x, y, width, height, scale);
    }

    private static bool IsDrawableSize(double value) => value <= float.MaxValue && (float)value > 0;

    public static void Write(IReadOnlyList<string> images, PdfDestination destination, CancellationToken token,
        Action<string, int>? observe = null, Action<Exception>? cleanupFailure = null, PlacementMode mode = PlacementMode.Fit,
        Action<int, int, int, Placement>? observePlacement = null, BlackInkMode blackInk = BlackInkMode.Rgb,
        IReadOnlyDictionary<string, byte[]>? imageHashes = null, bool replaceApproved = false)
    {
        if (blackInk is not (BlackInkMode.Rgb or BlackInkMode.ExactBlackK100)) throw new ArgumentOutOfRangeException(nameof(blackInk));
        if (images.Count < 1) throw new ArgumentOutOfRangeException(nameof(images));
        var fullPath = destination.Path;
        if (!string.Equals(Path.GetExtension(fullPath), ".pdf", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("PDF extension required");
        var directory = Path.GetDirectoryName(fullPath) ?? throw new ArgumentException("Destination unavailable");
        token.ThrowIfCancellationRequested();
        destination.Check(replaceApproved);
        using var rgb = new StagedPdf(directory, "", cleanupFailure);
        using (var stream = rgb.Create())
            StreamingPdfWriter.Write(stream, images, token, observe, mode, observePlacement, imageHashes);
        token.ThrowIfCancellationRequested();
        using var converted = blackInk == BlackInkMode.ExactBlackK100
            ? new StagedPdf(directory, "-k100", cleanupFailure) : null;
        if (converted is not null)
        {
            using var input = rgb.LockForReading(out _);
            using var output = converted.Create();
            K100BlackConverter.Convert(rgb.Name, output, token, observe);
        }
        var candidate = converted ?? rgb;
        observe?.Invoke("before_validation", images.Count);
        token.ThrowIfCancellationRequested();
        FileStamp validated;
        using (var stream = candidate.LockForReading(out validated))
        using (var check = PdfReader.Open(stream, PdfDocumentOpenMode.Import))
        {
            if (check.PageCount != images.Count) throw new InvalidDataException("PDF page count mismatch");
            foreach (var page in check.Pages)
            {
                token.ThrowIfCancellationRequested();
                if (Math.Abs(page.Width.Point - Width) > 0.01 || Math.Abs(page.Height.Point - Height) > 0.01)
                    throw new InvalidDataException("PDF page size mismatch");
            }
        }
        observe?.Invoke("after_validation", images.Count);
        observe?.Invoke("before_move", images.Count);
        token.ThrowIfCancellationRequested();
        destination.Commit(candidate.Name, validated, replaceApproved, token, cleanupFailure);
        candidate.Published();
    }

    // Hold the object identity from exclusive creation through validation and
    // cleanup. A different file at the temporary name is never ours to delete.
    private sealed class StagedPdf(string directory, string suffix, Action<Exception>? cleanupFailure) : IDisposable
    {
        internal string Name { get; } = Path.Combine(directory, $".YMMPrint-{Guid.NewGuid():N}{suffix}.tmp");
        private FileStamp? owned;

        internal FileStream Create()
        {
            var stream = new FileStream(Name, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            try
            {
                owned = FileStamp.Read(stream.SafeFileHandle);
                return stream;
            }
            catch (Exception ex)
            {
                stream.Dispose();
                cleanupFailure?.Invoke(ex); // Could not establish identity. Leave the file in place.
                throw;
            }
        }

        internal FileStream LockForReading(out FileStamp stamp)
        {
            FileStamp.CheckAttributes(File.GetAttributes(Name));
            var stream = new FileStream(Name, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                stamp = FileStamp.Read(stream.SafeFileHandle);
                if (owned is not { } original || !stamp.SameObject(original))
                    throw new InvalidDataException("Staged PDF replaced");
                return stream;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        internal void Published() => owned = null;

        public void Dispose()
        {
            if (owned is not { } original) return;
            try
            {
                if (!FileStamp.At(Name).SameObject(original)) throw new IOException("Staged PDF replaced");
                File.Delete(Name);
            }
            catch (FileNotFoundException) { } // Already consumed by ReplaceFile.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                cleanupFailure?.Invoke(ex);
            }
        }
    }
}
