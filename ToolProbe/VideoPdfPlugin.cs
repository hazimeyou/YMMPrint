using System.Runtime.CompilerServices;
using System.Windows;
using YukkuriMovieMaker.Plugin.Update;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Plugin.FileWriter;
using YukkuriMovieMaker.Project;

namespace YmmPrint.ToolProbe;

public sealed class VideoPdfPlugin : IVideoFileWriterPlugin
{
    // SDK 4.57 passes timeline.VideoInfo to both callbacks. Never fall back to
    // the last open project (or match by resolution/name) when identity differs.
    private static readonly ConditionalWeakTable<VideoInfo, VideoPdfModel> Models = new();
    public string Name => Texts.PluginName;
    // This metadata is consumed by YMM4. YMMPrint never polls or installs updates itself.
    public IPluginUpdater Updater { get; } = new GitHubReleasesPluginUpdater<VideoPdfPlugin>("hazimeyou", Distribution.Repository);
    public VideoFileWriterOutputPath OutputPathMode => VideoFileWriterOutputPath.File;
    public string GetFileExtention() => ".pdf";
    public bool NeedDownloadResources() => false;
    public Task DownloadResources(ProgressMessage progress, CancellationToken token) => Task.CompletedTask;
    public UIElement GetVideoConfigView(string projectName, VideoInfo videoInfo, int length) =>
        new VideoPdfPanel(Models.GetValue(videoInfo, static _ => new VideoPdfModel()), projectName, length);
    public IVideoFileWriter CreateVideoFileWriter(string path, VideoInfo videoInfo)
    {
        if (!Models.TryGetValue(videoInfo, out var model))
            throw new InvalidOperationException(Texts.SourceMissing);
        return model.Start(path, videoInfo.Width, videoInfo.Height);
    }
}

internal sealed class VideoPdfWriter(VideoPdfCapture capture, Action changed) : IVideoFileWriter
{
    private int disposed;
    public VideoFileWriterSupportedStreams SupportedStreams => VideoFileWriterSupportedStreams.Video;
    public void WriteAudio(float[] samples) { }
    public void WriteVideo(byte[] frame) => capture.WriteFrame(frame);
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try { capture.CloseCapture(); }
        finally { VideoExportSession.End(); changed(); }
    }
}
