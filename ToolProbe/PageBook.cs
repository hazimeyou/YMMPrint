using System.Globalization;
using System.IO;

namespace YmmPrint.ToolProbe;

internal readonly record struct PageEntry(string Project, int Frame, string Path, byte[] Hash, int Width, int Height);

// One dispatcher owns the book. A capture can supply repeated pages, so keep
// its staging area until the last page referencing that capture is removed.
internal sealed class PageBook
{
    internal const int MaxPages = 100_000;
    private readonly object sync = new();
    private readonly List<(PageEntry Page, VideoPdfCapture Source)> pages = new();
    private readonly Dictionary<VideoPdfCapture, int> references = new();
    private bool saving;
    private long revision;
    internal long Revision { get { lock (sync) return revision; } }

    internal int Count { get { lock (sync) return pages.Count; } }
    internal bool IsSaving { get { lock (sync) return saving; } }
    internal bool HasResidue { get { lock (sync) return references.ContainsValue(0); } }
    internal PageEntry this[int index]
    {
        get
        {
            lock (sync)
            {
                var page = pages[index].Page;
                return page with { Hash = (byte[])page.Hash.Clone() };
            }
        }
    }

    private void RequireIdle()
    {
        if (saving) throw new InvalidOperationException();
    }

    internal void Append(VideoPdfCapture capture, string project)
    {
        lock (sync)
        {
            RequireIdle();
            if (!capture.CanSave || references.ContainsKey(capture)) throw new InvalidOperationException();
            var count = capture.PageCount;
            var start = pages.Count;
            if (count < 1 || count > MaxPages - start) throw new ArgumentOutOfRangeException(nameof(capture));
            pages.EnsureCapacity(start + count);
            try
            {
                for (var i = 0; i < count; ++i)
                    pages.Add((capture.PageAt(i, project), capture));
                references.Add(capture, count);
                revision++;
            }
            catch
            {
                // On failure the caller still owns the entire capture.
                pages.RemoveRange(start, pages.Count - start);
                throw;
            }
        }
    }

    internal void Move(int index, int direction)
    {
        lock (sync)
        {
            RequireIdle();
            if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
            if ((uint)index >= (uint)pages.Count || (uint)(index + direction) >= (uint)pages.Count)
                throw new ArgumentOutOfRangeException(nameof(index));
            var other = index + direction;
            (pages[index], pages[other]) = (pages[other], pages[index]);
            revision++;
        }
    }

    internal void Remove(int index)
    {
        lock (sync)
        {
            RequireIdle();
            var source = pages[index].Source;
            pages.RemoveAt(index);
            revision++;
            if (--references[source] == 0) Release(source);
        }
    }

    internal bool TryClear(long confirmedRevision)
    {
        lock (sync)
        {
            // A modal confirmation can pump an unrelated capture completion.
            if (saving || confirmedRevision != revision) return false;
            revision++;
            var sources = references.Keys.ToArray();
            pages.Clear();
            foreach (var source in sources) Release(source);
            return true;
        }
    }

    private void Release(VideoPdfCapture source)
    {
        references[source] = 0;
        source.Discard();
        // A failed deletion is retried by Clear, even when Count is zero.
        if (!source.HasPending) references.Remove(source);
    }

    internal async Task SaveAsync(string directory, string plan, PlacementMode placement, BlackInkMode blackInk,
        CancellationToken token, Action<string> committed, Action<Exception> cleanupFailure,
        Func<string, Task<bool>> confirmReplace)
    {
        lock (sync)
        {
            RequireIdle();
            if (pages.Count == 0) throw new InvalidOperationException();
            saving = true;
        }
        try
        {
            // While saving, readers can inspect the list but no mutation or
            // cleanup is permitted. Never hold the lock across I/O or callbacks.
            token.ThrowIfCancellationRequested();
            var parts = Preflight(directory, plan, pages.Count, token);
            // Approval applies only to this plan and these inspected files. Never
            // start part 1 while a later replacement is still awaiting consent.
            foreach (var part in parts)
            {
                token.ThrowIfCancellationRequested();
                if (part.Destination.Exists && !await confirmReplace(part.Destination.Path).ConfigureAwait(false))
                    throw new OperationCanceledException();
            }
            foreach (var part in parts)
            {
                token.ThrowIfCancellationRequested();
                part.Destination.Check(approved: part.Destination.Exists);
            }
            var paths = new string[pages.Count];
            var hashes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            for (var i = 0; i < paths.Length; ++i)
            {
                token.ThrowIfCancellationRequested();
                var page = pages[i].Page;
                paths[i] = page.Path;
                if (!hashes.TryAdd(page.Path, page.Hash) && !hashes[page.Path].AsSpan().SequenceEqual(page.Hash))
                    throw new InvalidDataException();
            }
            foreach (var part in parts)
            {
                token.ThrowIfCancellationRequested();
                var images = new ArraySegment<string>(paths, part.Start, part.Length);
                try
                {
                    PdfExport.Write(images, part.Destination, token, cleanupFailure: cleanupFailure,
                        mode: placement, blackInk: blackInk, imageHashes: hashes, replaceApproved: part.Destination.Exists);
                }
                catch (IOException ex) when (!part.Destination.Exists && Path.Exists(part.Destination.Path))
                {
                    throw new DestinationConflictException(ex);
                }
                // Each move is atomic. A later failure must not erase a committed file.
                committed(part.Destination.Path);
            }
        }
        finally
        {
            lock (sync) saving = false;
        }
    }

    private readonly record struct Part(int Start, int Length, PdfDestination Destination);

    private static List<Part> Preflight(string directory, string plan, int count, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            throw new ArgumentException(nameof(directory));
        var root = Path.GetFullPath(directory);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException();
        var parts = new List<Part>();
        var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StringReader(plan);
        while (reader.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            var separator = line.IndexOf('=');
            if (separator < 1 || separator != line.LastIndexOf('=')) throw new FormatException();
            var range = line.AsSpan(0, separator);
            int first = 1, last = count;
            if (!range.SequenceEqual("*"))
            {
                var split = range.IndexOf('-');
                first = Number(split < 0 ? range : range[..split]);
                last = split < 0 ? first : Number(range[(split + 1)..]);
                if (first < 1 || last < first || last > count) throw new ArgumentOutOfRangeException(nameof(plan));
            }
            var name = line[(separator + 1)..];
            var stem = name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
            if (stem.Length is < 1 or > 251 || stem[0] == '.' || stem[^1] == '.' ||
                char.IsWhiteSpace(stem[0]) || char.IsWhiteSpace(stem[^1]) ||
                stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new FormatException();
            if (stem == name) name += ".pdf";
            var path = Path.Combine(root, name);
            if (!destinations.Add(path)) throw new FormatException();
            try { parts.Add(new Part(first - 1, last - first + 1, PdfOutputPolicy.Inspect(path))); }
            catch (ArgumentException ex) { throw new FormatException(null, ex); }
            catch (IOException ex) when (File.Exists(path) || Directory.Exists(path))
            {
                throw new DestinationConflictException(ex);
            }
        }
        if (parts.Count == 0) throw new FormatException();
        return parts;
    }

    private static int Number(ReadOnlySpan<char> digits)
    {
        if (digits.ContainsAnyExceptInRange('0', '9') ||
            !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            throw new FormatException();
        return value;
    }
}
