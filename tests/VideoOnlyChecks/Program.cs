using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Threading;

// Load the packaged plugin through the public SDK. No build-time plugin reference,
// application instance, video project, network query or visible window is required.
internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Run(args);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    static void Run(string[] args)
    {
        if (args is not [var sdk, var directory, var output, var repository]
            || !Path.IsPathFullyQualified(sdk) || !Path.IsPathFullyQualified(directory)
            || !Path.IsPathFullyQualified(output) || !Directory.Exists(Path.GetDirectoryName(output))
            || !output.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            || repository != "YMMPrint")
            throw new ArgumentException("Expected absolute SDK, package and unused PDF paths plus the repository name.");
        var rgb = Path.ChangeExtension(output, "rgb.pdf");
        if (Path.Exists(output) || Path.Exists(rgb)) throw new IOException("Use new output paths");

        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var api = Assembly.LoadFrom(Path.Combine(sdk, "YukkuriMovieMaker.Plugin.dll"));
        Assembly.LoadFrom(Path.Combine(sdk, "YukkuriMovieMaker.Controls.dll"));
        var host = Assembly.LoadFrom(Path.Combine(sdk, "YukkuriMovieMaker.dll"));
        var pair = (host.GetName().Version?.ToString(), Environment.Version.Major);
        if (pair is not ("4.57.0.1", 10) and not ("4.58.0.0", 11))
            throw new InvalidOperationException($"Unexpected SDK/runtime pair {pair}");
        var tool = api.GetType("YukkuriMovieMaker.Plugin.IToolPlugin", true)!;
        var factory = api.GetType("YukkuriMovieMaker.Plugin.FileWriter.IVideoFileWriterPlugin", true)!;
        var types = Assembly.LoadFrom(Path.Combine(directory, "ToolProbe.dll")).GetTypes();
        if (types.Any(tool.IsAssignableFrom)) throw new InvalidDataException("Unexpected tool registration");
        var entry = types.Single(factory.IsAssignableFrom);
        if (!entry.IsPublic || entry.IsAbstract) throw new InvalidDataException("Invalid writer registration");
        NativeLibrary.Load(Path.Combine(directory, "libSkiaSharp.dll"));
        var plugin = Activator.CreateInstance(entry)!;
        var localizer = api.GetType("YukkuriMovieMaker.Plugin.ILocalizePlugin", true)!;
        var texts = Activator.CreateInstance(types.Single(localizer.IsAssignableFrom))!;
        void SetLanguage(string name) =>
            localizer.GetMethod("SetCulture")!.Invoke(texts, [CultureInfo.GetCultureInfo(name)]);

        Console.WriteLine($"SDK {host.GetName().Version}, .NET {Environment.Version}, 0 tools, 1 writer");
        CheckUpdateMetadata(api, entry, plugin, repository);
        var writer = new WriterChecks(factory, plugin);
        foreach (var name in new[] { "en-US", "en-GB", "fr-FR", "zh-CN", "ja-JP" })
        {
            SetLanguage(name);
            writer.CheckMessages(name);
        }
        Console.WriteLine("PASS localized input validation and fallback, 5 cultures");

        var scratch = Directory.CreateTempSubdirectory("YMMPrint-checks-");
        Environment.SetEnvironmentVariable("TMP", scratch.FullName);
        Environment.SetEnvironmentVariable("TEMP", scratch.FullName);
        if (!Path.TrimEndingDirectorySeparator(Path.GetTempPath()).Equals(scratch.FullName, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Unable to isolate the plugin temporary files");

        writer.CheckExport(rgb, k100: false);
        writer.CheckJapaneseReplacement(rgb);
        SetLanguage("en-US");
        writer.CheckExport(output, k100: true);
        writer.CheckPageWorkflow(output);
        writer.CheckOverwrite(output);
        scratch.Delete(); // Non-recursive. Unexpected leftovers fail the run.
        Console.WriteLine("PASS synthetic WPF entry point. YMM4 host NOT_RUN");
    }

    // Exercise IPlugin.Updater, not just a similarly named concrete property.
    // Never call CheckUpdate or contact a catalog during an offline test.
    private static void CheckUpdateMetadata(Assembly api, Type entry, object plugin, string repository)
    {
        var contract = api.GetType("YukkuriMovieMaker.Plugin.IPlugin", true)!;
        var property = contract.GetProperty("Updater")!;
        var updater = property.GetValue(plugin) ?? throw new InvalidDataException("Updater not exposed");
        var url = (string)property.PropertyType.GetProperty("PluginUrl")!.GetValue(updater)!;
        if (url.TrimEnd('/') != "https://github.com/hazimeyou/" + repository)
            throw new InvalidDataException($"Unexpected update URL: {url}");
        var current = property.PropertyType.GetProperty("CurrentVersion")!.GetValue(updater)!;
        var version = current.GetType();
        var expected = entry.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion.Split('+')[0].Split('-', 2);
        if (version.GetProperty("Version")!.GetValue(current)?.ToString() != expected[0] ||
            (version.GetProperty("Suffix")!.GetValue(current) as string ?? "") != (expected.ElementAtOrDefault(1) ?? ""))
            throw new InvalidDataException("Portal version differs from package assembly");

        object Parse(string name)
        {
            object?[] values = [name, null];
            if (!(bool)version.GetMethod("TryParse")!.Invoke(null, values)!) throw new FormatException(name);
            return values[1]!;
        }
        int Compare(object candidate, string installed) =>
            (int)version.GetMethod("CompareTo")!.Invoke(candidate, [Parse(installed)])!;
        var previous = Parse("0.1.0");
        if (Compare(previous, "0.1.0") != 0 || Compare(previous, "0.0.1-rc.1") <= 0)
            throw new InvalidDataException("Unexpected initial release version comparison");

        var currentName = string.Join('-', expected);
        if (Compare(current, currentName) != 0 || Compare(Parse("0.1.1"), "0.1.0") <= 0 ||
            (currentName == "0.1.1" && Compare(current, "0.1.0") <= 0))
            throw new InvalidDataException("Unexpected portal update comparison");
        Console.WriteLine($"PASS {url} {currentName}, current vs 0.1.0: {Compare(current, "0.1.0")}");
    }
}
