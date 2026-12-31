using System.Collections;
using System.Globalization;

namespace YmmPrint.ToolProbe;

internal static class FrameSelection
{
    public static bool IsValid(int frame, int total) => total > 0 && frame >= 0 && frame < total;

    // '*' is the entire selected export range, whose size is unknown in the settings UI.
    internal static Sequence? ParseRequest(string input) =>
        input.Trim() == "*" ? null : Parse(input, int.MaxValue);

    internal static Sequence All(int count) => count > 0
        ? new Sequence([(0, count - 1, count)])
        : throw new ArgumentOutOfRangeException(nameof(count));

    public static Sequence Parse(string input, int total)
    {
        var segments = new List<(int First, int Last, int End)>();
        long count = 0;
        foreach (var part in input.Split(','))
        {
            var range = part.Trim().Split('-');
            if (range.Length is < 1 or > 2 || !int.TryParse(range[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var first))
                throw new FormatException("Invalid frame selection");
            var last = first;
            if (range.Length == 2 && !int.TryParse(range[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out last))
                throw new FormatException("Invalid frame range");
            if (!IsValid(first, total) || !IsValid(last, total)) throw new ArgumentOutOfRangeException(nameof(input));
            count += Math.Abs((long)last - first) + 1;
            // IReadOnlyList uses Int32 indices. Do not expand ranges into a page-sized array.
            if (count > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(input), "Page count exceeds the supported index range");
            segments.Add((first, last, (int)count));
        }
        return new Sequence(segments.ToArray());
    }

    internal sealed class Sequence : IReadOnlyList<int>
    {
        private readonly (int First, int Last, int End)[] segments;
        private readonly (int First, int Last)[] unique;
        internal Sequence((int First, int Last, int End)[] segments)
        {
            this.segments = segments;
            var merged = new List<(int First, int Last)>();
            foreach (var item in segments.Select(s => (First: Math.Min(s.First, s.Last), Last: Math.Max(s.First, s.Last))).OrderBy(s => s.First))
            {
                if (merged.Count > 0 && (long)item.First <= (long)merged[^1].Last + 1)
                    merged[^1] = (merged[^1].First, Math.Max(merged[^1].Last, item.Last));
                else merged.Add(item);
            }
            unique = merged.ToArray();
            DistinctCount = (int)unique.Sum(s => (long)s.Last - s.First + 1);
        }
        public int Count => segments[^1].End;
        public int Length => Count;
        public int DistinctCount { get; }
        public int this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                var low = 0; var high = segments.Length - 1;
                while (low < high) { var mid = low + (high - low) / 2; if (segments[mid].End <= index) low = mid + 1; else high = mid; }
                var segment = segments[low];
                var offset = index - (low == 0 ? 0 : segments[low - 1].End);
                return segment.First + (segment.First <= segment.Last ? offset : -offset);
            }
        }
        internal bool Exceeds(int length) => unique[^1].Last >= length;
        public bool Contains(int frame)
        {
            // The video writer calls this for every frame, even between selected ranges.
            var low = 0;
            var high = unique.Length - 1;
            while (low <= high)
            {
                var mid = low + (high - low) / 2;
                var interval = unique[mid];
                if (frame < interval.First) high = mid - 1;
                else if (frame > interval.Last) low = mid + 1;
                else return true;
            }
            return false;
        }
        public IEnumerable<int> UniqueFrames()
        {
            foreach (var segment in unique)
                for (var frame = segment.First;; frame++) { yield return frame; if (frame == segment.Last) break; }
        }
        public IEnumerator<int> GetEnumerator()
        {
            foreach (var segment in segments)
                for (var frame = segment.First;; frame += segment.First <= segment.Last ? 1 : -1)
                { yield return frame; if (frame == segment.Last) break; }
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public IReadOnlyList<string> MapPaths(Func<int, string> path) => new Paths(this, path);
        private sealed class Paths(Sequence frames, Func<int, string> path) : IReadOnlyList<string>
        {
            public int Count => frames.Count;
            public string this[int index] => path(frames[index]);
            public IEnumerator<string> GetEnumerator() => frames.Select(path).GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
