global using YmmPrint.ToolProbe.Localization;
using System.Globalization;
using System.IO;

namespace YmmPrint.ToolProbe.Localization;

public partial class Texts
{
    // YMM4 sets the selected culture at startup via the generated ILocalizePlugin.
    static Texts() => Culture = CultureInfo.GetCultureInfo("ja-JP");
}

internal static class Messages
{
    internal static string Format(string template, params object[] values) =>
        string.Format(Texts.Culture, template, values);

    internal static string FrameError(Exception error) =>
        error is FormatException ? Texts.InvalidFrames : Texts.FrameLimit;

    internal static string StorageError(Exception error, string fallback) => error switch
    {
        DirectoryNotFoundException => Texts.NoDirectory,
        UnauthorizedAccessException => Texts.Access,
        IOException io when (io.HResult & 0xffff) is 39 or 112 => Texts.Storage,
        InvalidDataException => Texts.InvalidData,
        _ => fallback
    };
}
