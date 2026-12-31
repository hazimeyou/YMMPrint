using System.IO.Compression;
using System.IO;
using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;

namespace YmmPrint.ToolProbe;

internal enum BlackInkMode { Rgb, ExactBlackK100 }

// Only consumes this application's image-only Skia PDF, never arbitrary user PDFs.
// Non-black samples keep their DeviceRGB/DeviceGray space. Opaque zero is removed from that
// image and painted with a one-bit stencil in DeviceCMYK(0,0,0,1), overprint off.
internal static class K100BlackConverter
{
    private const string MaskName = "/YMMPrintK100";
    private const string StateName = "/YMMPrintK100State";
    private const int MaximumPixels = 32 * 1024 * 1024;

    public static void Convert(string source, Stream output, CancellationToken token, Action<string, int>? observe)
    {
        token.ThrowIfCancellationRequested();
        using var document = PdfReader.Open(source, PdfDocumentOpenMode.Modify);
        // PDFsharp's default adds a DeviceRGB transparency group on save,
        // which would convert the K-only stencil back into RGB/rich black.
        document.Options.ColorMode = PdfColorMode.Undefined;
        using var compressed = new MemoryStream();
        var buffers = new ImageBuffers(compressed);
        var convertedImages = new Dictionary<PdfDictionary, ConvertedImage>(ReferenceEqualityComparer.Instance);
        for (var index = 0; index < document.PageCount; index++)
        {
            token.ThrowIfCancellationRequested();
            ConvertPage(document, document.Pages[index], convertedImages, buffers, token);
            observe?.Invoke("k100_page_converted", index + 1);
            // Decoded buffers are reused by the next page. Keep the diagnostic stage name for existing callers.
            observe?.Invoke("k100_buffers_released", index + 1);
        }
        token.ThrowIfCancellationRequested();
        var pageCount = document.PageCount;
        document.Save(output, false);
        token.ThrowIfCancellationRequested();
        observe?.Invoke("k100_saved", pageCount);
    }

    private sealed class ImageBuffers(MemoryStream compressed)
    {
        public byte[] Rgb = [];
        public byte[] Alpha = [];
        public byte[] Stencil = [];
        public MemoryStream Compressed { get; } = compressed;
    }

    private static Span<byte> Samples(PdfDictionary image, int components, int width, int height, ref byte[] buffer)
    {
        if (image.Elements.GetInteger("/BitsPerComponent") != 8 || image.Elements.ContainsKey("/Decode")
            || image.Elements.ContainsKey("/Mask") || image.Stream is null)
            throw new InvalidDataException("Unsupported K100 image encoding");
        var size = checked(width * height * components);
        if (buffer.Length < size) buffer = new byte[size];
        var decoded = buffer.AsSpan(0, size);
        if (image.Elements.GetName("/Filter") == "/FlateDecode" && !image.Elements.ContainsKey("/DecodeParms"))
        {
            // Decode into the final buffer instead of growing and copying a MemoryStream.
            using var encoded = new MemoryStream(image.Stream.Value, writable: false);
            using var inflater = new ZLibStream(encoded, CompressionMode.Decompress);
            inflater.ReadExactly(decoded);
            if (inflater.ReadByte() != -1) throw new InvalidDataException("Invalid K100 image samples");
            return decoded;
        }
        var bytes = image.Stream.UnfilteredValue;
        if (bytes.Length != size) throw new InvalidDataException("Invalid K100 image samples");
        bytes.CopyTo(decoded);
        return decoded;
    }

    private static void SetSamples(PdfDictionary image, ReadOnlySpan<byte> bytes, MemoryStream compressed)
    {
        compressed.SetLength(0);
        // For nearly incompressible RGB the source stream predicts the buffer size well.
        // Avoid repeated large reallocations and expensive searches for distant matches.
        var noisy = image.Stream is { } original && bytes.Length >= 1024 * 1024
            && image.Elements.GetName("/Filter") == "/FlateDecode" && original.Value.Length >= bytes.Length * 0.9;
        if (noisy && compressed.Capacity < bytes.Length)
            compressed.Capacity = bytes.Length + bytes.Length / 64;
        using (var encoder = noisy
            ? new ZLibStream(compressed, new ZLibCompressionOptions { CompressionStrategy = ZLibCompressionStrategy.RunLengthEncoding }, true)
            : new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            encoder.Write(bytes);
        var encoded = compressed.ToArray();
        image.Elements.SetName("/Filter", "/FlateDecode");
        image.Elements.Remove("/DecodeParms");
        if (image.Stream is null) image.CreateStream(encoded);
        else image.Stream.Value = encoded;
    }

    private static PdfDictionary CopyEntries(PdfDictionary original, PdfDocument document)
    {
        var copy = new PdfDictionary(document);
        foreach (var key in original.Elements.Keys) copy.Elements[key] = original.Elements[key];
        return copy;
    }

    private sealed record ConvertedImage(int BlackPixels, PdfDictionary? Stencil);

    private static void ConvertPage(PdfDocument document, PdfPage page,
        Dictionary<PdfDictionary, ConvertedImage> convertedImages, ImageBuffers buffers, CancellationToken token)
    {
        if (page.Elements.ContainsKey("/Group") || page.Rotate != 0)
            throw new InvalidDataException("Unsupported K100 page context");
        var resources = page.Elements.GetDictionary("/Resources") ?? throw new InvalidDataException("Missing image resources");
        var objects = resources.Elements.GetDictionary("/XObject") ?? throw new InvalidDataException("Missing images");
        if (objects.Elements.Count != 1 || objects.Elements.ContainsKey(MaskName)) throw new InvalidDataException("Expected one source image");
        var imageName = objects.Elements.Keys.Single();
        var image = objects.Elements.GetDictionary(imageName) ?? throw new InvalidDataException("Missing source image");
        if (!convertedImages.TryGetValue(image, out var converted))
        {
            converted = ConvertImage(document, image, buffers, token);
            convertedImages.Add(image, converted);
        }
        page.Elements.SetInteger("/YMMPrintK100Pixels", converted.BlackPixels);
        if (converted.Stencil is null) return;
        var transform = FindImageTransform(page, imageName);
        // Draw the shared stencil with each page's original placement and clipping.
        resources = CopyEntries(resources, document);
        objects = CopyEntries(objects, document);
        resources.Elements["/XObject"] = objects;
        page.Elements["/Resources"] = resources;
        objects.Elements[MaskName] = converted.Stencil.Reference!;
        var states = resources.Elements.GetDictionary("/ExtGState");
        states = states is null ? new PdfDictionary(document) : CopyEntries(states, document);
        resources.Elements["/ExtGState"] = states;
        if (states.Elements.ContainsKey(StateName)) throw new InvalidDataException("K100 resource collision");
        var state = new PdfDictionary(document);
        state.Elements.SetName("/Type", "/ExtGState"); state.Elements.SetName("/BM", "/Normal");
        state.Elements.SetBoolean("/OP", false); state.Elements.SetBoolean("/op", false);
        state.Elements.SetInteger("/OPM", 0); state.Elements.SetReal("/ca", 1); state.Elements.SetReal("/CA", 1);
        state.Elements.SetName("/SMask", "/None");
        document.Internals.AddObject(state); states.Elements[StateName] = state.Reference!;
        var text = FormattableString.Invariant($"q\n0 0 {page.Width.Point:0.################} {page.Height.Point:0.################} re W n\n{StateName} gs\n0 0 0 1 k\n{transform.A:0.################} {transform.B:0.################} {transform.C:0.################} {transform.D:0.################} {transform.E:0.################} {transform.F:0.################} cm\n{MaskName} Do\nQ\n");
        // AppendContent preserves the original graphics state, including Skia's root CTM.
        page.Contents.AppendContent().CreateStream(Encoding.ASCII.GetBytes(text));
    }

    private static ConvertedImage ConvertImage(PdfDocument document, PdfDictionary image, ImageBuffers buffers, CancellationToken token)
    {
        var colorSpace = image.Elements.GetName("/ColorSpace");
        var components = colorSpace == "/DeviceGray" ? 1 : 3;
        if (image.Elements.GetName("/Subtype") != "/Image" || colorSpace is not ("/DeviceRGB" or "/DeviceGray")
            || image.Elements.GetBoolean("/ImageMask") || image.Elements.GetBoolean("/Interpolate"))
            throw new InvalidDataException("K100 requires a lossless RGB or gray image");
        var width = image.Elements.GetInteger("/Width"); var height = image.Elements.GetInteger("/Height");
        if (width <= 0 || height <= 0 || (long)width * height > MaximumPixels) throw new InvalidDataException("K100 image exceeds pixel limit");
        var rgb = Samples(image, components, width, height, ref buffers.Rgb);
        Span<byte> alpha = [];
        if (image.Elements.ContainsKey("/SMask"))
        {
            var mask = image.Elements.GetDictionary("/SMask") ?? throw new InvalidDataException("Invalid alpha image");
            if (mask.Elements.GetName("/ColorSpace") != "/DeviceGray" || mask.Elements.GetInteger("/Width") != width
                || mask.Elements.GetInteger("/Height") != height || mask.Elements.ContainsKey("/Matte"))
                throw new InvalidDataException("Unsupported alpha image");
            alpha = Samples(mask, 1, width, height, ref buffers.Alpha);
        }
        var stride = (width + 7) / 8;
        var stencilSize = checked(stride * height);
        if (buffers.Stencil.Length < stencilSize) buffers.Stencil = new byte[stencilSize];
        var stencil = buffers.Stencil.AsSpan(0, stencilSize);
        stencil.Fill(255);
        var changed = 0;
        for (var y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (var x = 0; x < width; x++)
            {
                var pixel = y * width + x; var offset = pixel * components;
                if (rgb[offset] != 0 || (components == 3 && (rgb[offset + 1] != 0 || rgb[offset + 2] != 0))
                    || (!alpha.IsEmpty && alpha[pixel] != 255)) continue;
                stencil[y * stride + x / 8] &= (byte)~(128 >> (x % 8));
                for (var channel = 0; channel < components; channel++) rgb[offset + channel] = 255;
                changed++;
            }
        }
        if (changed == 0) return new(0, null);
        // All pages using this image need the same sample replacement. Keep one
        // encoded image and stencil; each page adds its own stencil draw.
        SetSamples(image, rgb, buffers.Compressed);
        var ink = new PdfDictionary(document);
        ink.Elements.SetName("/Type", "/XObject"); ink.Elements.SetName("/Subtype", "/Image");
        ink.Elements.SetInteger("/Width", width); ink.Elements.SetInteger("/Height", height);
        ink.Elements.SetInteger("/BitsPerComponent", 1); ink.Elements.SetBoolean("/ImageMask", true);
        ink.Elements.SetBoolean("/Interpolate", false);
        SetSamples(ink, stencil, buffers.Compressed); // default Decode [0 1]: zero bit paints current ink.
        document.Internals.AddObject(ink);
        return new(changed, ink);
    }

    private readonly record struct Matrix(double A, double B, double C, double D, double E, double F)
    {
        public Matrix Then(Matrix n) => new(A * n.A + C * n.B, B * n.A + D * n.B,
            A * n.C + C * n.D, B * n.C + D * n.D, A * n.E + C * n.F + E, B * n.E + D * n.F + F);
    }

    private static Matrix FindImageTransform(PdfPage page, string name)
    {
        var current = new Matrix(1, 0, 0, 1, 0, 0); var stack = new Stack<Matrix>();
        Matrix? found = null;
        foreach (var item in ContentReader.ReadContent(page))
        {
            if (item is not COperator op) throw new InvalidDataException("Unsupported image content");
            switch (op.OpCode.Name)
            {
                case "q": stack.Push(current); break;
                case "Q": if (!stack.TryPop(out current)) throw new InvalidDataException("Unbalanced graphics state"); break;
                case "cm":
                    var values = op.Operands.Cast<CObject>().Select(x => x switch
                    { CInteger integer => (double)integer.Value, CReal real => real.Value, _ => throw new InvalidDataException("Invalid image matrix") }).ToArray();
                    if (values.Length != 6 || values.Any(x => !double.IsFinite(x))) throw new InvalidDataException("Invalid image matrix");
                    current = current.Then(new(values[0], values[1], values[2], values[3], values[4], values[5])); break;
                case "Do":
                    if (found is not null || op.Operands.Count != 1 || op.Operands[0] is not CName n || n.Name != name)
                        throw new InvalidDataException("Unexpected image draw");
                    found = current; break;
                case "RG": case "rg": case "gs": case "re": case "W": case "W*": case "n": break;
                default: throw new InvalidDataException("Unsupported generated PDF content");
            }
        }
        if (stack.Count != 0 || found is null) throw new InvalidDataException("Missing image draw");
        return found.Value;
    }
}
