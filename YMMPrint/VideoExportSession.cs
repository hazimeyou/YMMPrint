namespace YmmPrint.ToolProbe;

// All timelines share a single capture/save slot, independent of the settings panel lifetime.
internal static class VideoExportSession
{
    private static int active;

    internal static bool TryBegin() => Interlocked.CompareExchange(ref active, 1, 0) == 0;
    internal static void End() => Interlocked.Exchange(ref active, 0);
}
