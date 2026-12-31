using System.IO;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using SkiaSharp;

namespace YmmPrint.ToolProbe;

// Only image pages are supported. Native Skia resources never outlive this write.
internal static class StreamingPdfWriter
{
    private const float Width = 188f * 72f / 25.4f;
    private const float Height = 263f * 72f / 25.4f;

    // Skia calls Write, Flush and Position from native code. Never let a disk
    // error escape the callback. Keep counting discarded bytes so Skia can
    // unwind normally, then rethrow on the managed side before publication.
    // The caller owns the destination stream.
    private sealed class CallbackStream(Stream destination) : Stream
    {
        private long position = destination.CanSeek ? destination.Position : 0;
        private Exception? failure;

        public override void Write(byte[] buffer, int offset, int count)
        {
            position += count;
            if (failure is not null) return;
            try { destination.Write(buffer, offset, count); }
            catch (Exception ex) { failure = ex; }
        }

        public override void Flush()
        {
            if (failure is not null) return;
            try { destination.Flush(); }
            catch (Exception ex) { failure = ex; }
        }

        public void ThrowIfFailed()
        {
            if (failure is not null) ExceptionDispatchInfo.Throw(failure);
        }

        public override long Position { get => position; set => throw new NotSupportedException(); }
        public override long Length => position;
        public override bool CanWrite => true;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    // Follow chunk boundaries so a second PNG or a copied IEND cannot hide trailing data.
    private static bool HasFinalPngEnd(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> end = [0, 0, 0, 0, 0x49, 0x45, 0x4e, 0x44, 0xae, 0x42, 0x60, 0x82];
        if (data.Length < 8) return false;
        data = data[8..]; // SKCodec has identified the PNG signature.
        while (data.Length >= 12)
        {
            if (data.Slice(4, 4).SequenceEqual("IEND"u8))
                return data.SequenceEqual(end);
            var length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data);
            if (length > data.Length - 12) return false;
            data = data[((int)length + 12)..];
        }
        return false;
    }

    private static SKImage LoadPageImage(SKData data)
    {
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Invalid page image");
        // Both capture paths write PNG. Skia can finish decoding the last row
        // before the final IEND chunk (zero length, type and CRC) was written.
        if (codec.EncodedFormat != SKEncodedImageFormat.Png || !HasFinalPngEnd(data.AsSpan()))
            throw new InvalidDataException("Expected a complete PNG page image");

        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > 32 * 1024 * 1024)
            throw new InvalidDataException("Page image exceeds the supported size");
        // PDF stores colour and alpha separately. A premultiplied decode followed
        // by unpremultiplication rounds the RGB channels at translucent edges.
        if (info.AlphaType != SKAlphaType.Opaque)
            info = info.WithColorType(SKColorType.Bgra8888).WithAlphaType(SKAlphaType.Unpremul);

        // A lazy image can still be drawn after a partial PNG decode. Require
        // complete pixel data before handing a page to the PDF backend.
        using var pixels = new SKBitmap(info);
        var result = codec.GetPixels(info, pixels.GetPixels());
        if (result != SKCodecResult.Success)
            throw new InvalidDataException($"Cannot decode page image: {result}");
        pixels.SetImmutable();
        return SKImage.FromBitmap(pixels) ?? throw new InvalidDataException("Invalid decoded image");
    }

    private static SKImage GetPageImage(string path, bool again,
        Dictionary<string, (SKImage Image, byte[] Digest)> repeats, byte[]? expected, out bool retained)
    {
        using var data = SKData.Create(path) ?? throw new InvalidDataException("Cannot read page image");
        // Verify the exact bytes passed to the decoder even on the first page.
        if (expected is not null && !SHA256.HashData(data.AsSpan()).AsSpan().SequenceEqual(expected))
            throw new InvalidDataException("Staged page image changed before PDF export");
        if (repeats.TryGetValue(path, out var cached))
        {
            // A changed or damaged staging file must not be hidden by the cache.
            if (expected is null && !SHA256.HashData(data.AsSpan()).AsSpan().SequenceEqual(cached.Digest))
                throw new InvalidDataException("Repeated page image changed during PDF export");
            retained = again;
            if (!retained) repeats.Remove(path);
            return cached.Image;
        }

        var image = LoadPageImage(data);
        retained = again && repeats.Count < 2 && (long)image.Info.RowBytes * image.Height <= 32L * 1024 * 1024;
        if (retained)
        {
            try { repeats.Add(path, (image, expected ?? SHA256.HashData(data.AsSpan()))); }
            catch { image.Dispose(); throw; }
        }
        return image;
    }

    public static void Write(Stream output, IReadOnlyList<string> images, CancellationToken token, Action<string, int>? observe,
        PlacementMode mode = PlacementMode.Fit, Action<int, int, int, PdfExport.Placement>? observePlacement = null,
        IReadOnlyDictionary<string, byte[]>? imageHashes = null)
    {
        using var stream = new CallbackStream(output);
        WriteDocument(stream, images, token, observe, mode, observePlacement, imageHashes);
        stream.Flush();
        stream.ThrowIfFailed();
        observe?.Invoke("saved", images.Count);
    }

    private static void WriteDocument(CallbackStream output, IReadOnlyList<string> images, CancellationToken token,
        Action<string, int>? observe, PlacementMode mode, Action<int, int, int, PdfExport.Placement>? observePlacement,
        IReadOnlyDictionary<string, byte[]>? imageHashes)
    {
        // Skia quantizes MediaBox to raster DPI. 7200 limits rounding to 0.01 pt;
        // it does not resample the embedded source image.
        using var document = SKDocument.CreatePdf(output, new SKDocumentPdfMetadata(7200f, 101))
            ?? throw new InvalidOperationException("PDF document unavailable");
        // Retain only imminent repeats. Two slots of at most 32 MiB each cover A,A and A,B,A.
        var repeats = new Dictionary<string, (SKImage Image, byte[] Digest)>(StringComparer.Ordinal);
        try
        {
            output.ThrowIfFailed();
            observe?.Invoke("document", 0);
            var index = 0;
            foreach (var path in images)
            {
                token.ThrowIfCancellationRequested();
                if (!File.Exists(path)) throw new FileNotFoundException("Image unavailable");
                var again = (index < images.Count - 1 && images[index + 1] == path)
                    || (index < images.Count - 2 && images[index + 2] == path);
                var image = GetPageImage(path, again, repeats, imageHashes?[path], out var retained);
                using (retained ? null : image)
                {
                    observe?.Invoke("image_loaded", index);
                    var placement = PdfExport.CalculatePlacement(image.Width, image.Height, PdfExport.PageWidthPt, PdfExport.PageHeightPt, mode);
                    var canvas = document.BeginPage(Width, Height);
                    if (mode == PlacementMode.Fill)
                        canvas.ClipRect(SKRect.Create((float)PdfExport.PageWidthPt, (float)PdfExport.PageHeightPt));
                    canvas.DrawImage(image, SKRect.Create((float)placement.X, (float)placement.Y, (float)placement.Width, (float)placement.Height));
                    document.EndPage();
                    output.ThrowIfFailed();
                    observePlacement?.Invoke(index + 1, image.Width, image.Height, placement);
                    observe?.Invoke("page_drawn", ++index);
                }
                observe?.Invoke(retained ? "image_retained" : "image_disposed", index);
            }
            token.ThrowIfCancellationRequested();
            document.Close();
        }
        catch
        {
            document.Abort();
            throw;
        }
        finally
        {
            foreach (var entry in repeats.Values) entry.Image.Dispose();
        }
    }
}
