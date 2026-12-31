using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed partial class WriterChecks(Type factory, object plugin)
{
    private const int Width = 65, Height = 97;
    private const string Order = "2-0,2";
    private readonly MethodInfo create = factory.GetMethod("CreateVideoFileWriter")!;

    private object NewVideo()
    {
        var type = create.GetParameters()[1].ParameterType;
        var info = Activator.CreateInstance(type)!;
        type.GetProperty("Width")!.SetValue(info, Width);
        type.GetProperty("Height")!.SetValue(info, Height);
        return info;
    }

    private UIElement View(object info) =>
        (UIElement)factory.GetMethod("GetVideoConfigView")!.Invoke(plugin, ["Synthetic", info, 3])!;

    private IDisposable Start(string path, object info) => (IDisposable)create.Invoke(plugin, [path, info])!;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static IEnumerable<DependencyObject> Children(DependencyObject parent)
    {
        foreach (var item in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            yield return item;
            foreach (var nested in Children(item)) yield return nested;
        }
    }

    private static Button Action(UIElement panel, string label) =>
        Children(panel).OfType<Button>().Single(b => Equals(b.Content, label));

    private static void Click(Button button)
    {
        Require(button.IsEnabled && button.Visibility == Visibility.Visible, $"Unavailable action: {button.Content}");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void WaitForIdle(Button cancel) => WaitUntil(() => !cancel.IsEnabled);

    private static void WaitUntil(Func<bool> done)
    {
        if (done()) return; // Some failures are reported synchronously.
        var elapsed = Stopwatch.StartNew();
        var loop = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) =>
        {
            if (done() || elapsed.Elapsed > TimeSpan.FromSeconds(15)) loop.Continue = false;
        };
        timer.Start();
        try { Dispatcher.PushFrame(loop); }
        finally { timer.Stop(); }
        Require(done(), "Timed out waiting for PDF actions");
    }

    internal void CheckMessages(string culture)
    {
        var panel = View(NewVideo());
        var english = culture.StartsWith("en-", StringComparison.Ordinal);
        var save = Action(panel, english ? "Save PDF" : "PDFを保存");
        Require(!save.IsEnabled, "Save enabled before capture");
        Children(panel).OfType<TextBox>().Single().Text = "1--";
        var prefix = english ? "Enter frame numbers" : "フレーム番号";
        Require(Children(panel).OfType<TextBlock>().Any(t => t.Text.StartsWith(prefix, StringComparison.Ordinal)),
            $"Missing localized input guidance: {culture}");
    }

    private static byte[] Frame(int frame)
    {
        // SDK byte stream is premultiplied BGRA. Include a half-transparent black,
        // a blue value of one, two fully black corners and a black rectangle.
        var data = new byte[4 * Width * Height];
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Width; x++)
        {
            var i = 4 * (y * Width + x);
            data[i + 3] = 255;
            if (y == 0 && x == 1) { data[i + 3] = 128; continue; }
            if (y == 0 && x == 2) { data[i] = 1; continue; }
            if ((y == 0 && x == 0) || (y == Height - 1 && x == Width - 1)
                || (x >= 25 && x < 40 && y >= 43 && y < 54)) continue;
            data[i] = (byte)((3 * x + 7 * y + 53 * frame) % 256);
            data[i + 1] = (byte)(y + 1);
            data[i + 2] = (byte)(x + 1);
        }
        return data;
    }

    private void Capture(string path, object info, int count)
    {
        using var writer = Start(path, info);
        var other = NewVideo();
        _ = View(other);
        try
        {
            using var unexpected = Start(path, other);
            throw new InvalidDataException("Overlapping capture accepted");
        }
        catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { }
        var write = create.ReturnType.GetMethod("WriteVideo", [typeof(byte[])])!;
        for (int frame = 0; frame < count; frame++)
        {
            var bytes = Frame(frame);
            write.Invoke(writer, [bytes]);
            Array.Clear(bytes); // A later save must not depend on the caller retaining this buffer.
        }
    }

    private static string[] StageFiles() =>
        Directory.GetFiles(Path.GetTempPath(), "frame-*.png", SearchOption.AllDirectories).Order().ToArray();

    private static string[] Fingerprints() =>
        StageFiles().Select(p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))).ToArray();

    internal void CheckExport(string output, bool k100)
    {
        var info = NewVideo();
        var panel = View(info);
        var controls = Children(panel).ToArray();
        var frames = controls.OfType<TextBox>().Single();
        var ink = Find<CheckBox>(panel, "Ink");
        Find<CheckBox>(panel, "Automatic").IsChecked = false;
        var placement = controls.OfType<ComboBox>().Single();
        Require(placement.SelectedIndex == 0 && ink.IsChecked == false && frames.Text == "0", "Unexpected defaults");
        frames.Text = Order;
        if (k100) { ink.IsChecked = true; placement.SelectedIndex = 1; }
        var saveText = k100 ? "Save PDF" : "PDFを保存";
        var originalSave = Action(panel, saveText);

        Capture(output, info, 2); // Stop before the last requested frame.
        Require(!File.Exists(output) && !originalSave.IsEnabled && frames.IsEnabled && StageFiles().Length == 0,
            "Incomplete capture offered a save or leaked images");
        Capture(output, info, 3);
        Drain();
        Require(!File.Exists(output) && originalSave.IsEnabled, "Capture finalized without confirmation");

        panel = View(info); // Reopen the settings, just as after video output.
        var save = Action(panel, saveText);
        var cancel = Action(panel, k100 ? "Cancel save" : "保存を中止");
        var selection = Children(panel).OfType<TextBox>().Single();
        var fingerprints = Fingerprints();
        Require(!originalSave.IsEnabled && save.IsEnabled && !selection.IsEnabled && selection.Text == Order
            && fingerprints.Length == 3, "Pending capture changed when reopening the settings");

        // Simulate a file appearing after capture. DeleteOnClose applies only to our
        // own new sentinel. Its handle stays open while the plugin attempts to save.
        using (var guard = new FileStream(output, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read,
            4096, FileOptions.DeleteOnClose))
        {
            guard.WriteByte(123);
            guard.Flush();
            Click(save);
            WaitForIdle(cancel);
            guard.Position = 0;
            Require(guard.Length == 1 && guard.ReadByte() == 123 && save.IsEnabled
                && HasText(panel, k100 ? "A file or folder already" : "同名のファイル"),
                "Existing file changed or collision not reported");
        }

        // A valid PNG from a different frame must be rejected, even when its size
        // matches. Restrict the substitution to this process's synthetic capture.
        var staged = StageFiles();
        var original = File.ReadAllBytes(staged[0]);
        try
        {
            File.WriteAllBytes(staged[0], File.ReadAllBytes(staged[1]));
            Click(save);
            WaitForIdle(cancel);
            Require(!File.Exists(output) && save.IsEnabled
                && HasText(panel, k100 ? "Image or PDF validation failed" : "画像またはPDFの検証に失敗"),
                "Changed capture was accepted or a different error was reported");
            CheckTemporaryPdfs(output);
        }
        finally { File.WriteAllBytes(staged[0], original); }

        // Cancel immediately when the real WPF cancel button becomes available,
        // before worker scheduling. No sleep, filesystem watcher or timing race.
        var visibility = DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(Button));
        bool requested = false;
        void RequestCancel(object? sender, EventArgs args)
        {
            if (cancel.Visibility != Visibility.Visible || requested) return;
            requested = true;
            Click(cancel);
        }
        visibility.AddValueChanged(cancel, RequestCancel);
        try { Click(save); WaitForIdle(cancel); }
        finally { visibility.RemoveValueChanged(cancel, RequestCancel); }
        Require(requested && HasText(panel, k100 ? "Save canceled" : "保存を中止しました")
            && !File.Exists(output) && save.IsEnabled && !selection.IsEnabled
            && Fingerprints().SequenceEqual(fingerprints), "Cancellation did not preserve the pending capture");
        CheckTemporaryPdfs(output);

        Click(save);
        WaitForIdle(cancel);
        Require(File.Exists(output) && !save.IsEnabled && selection.IsEnabled && StageFiles().Length == 0,
            "Retry failed or leaked staged files");
        CheckTemporaryPdfs(output);
        Console.WriteLine($"PASS {(k100 ? "K100 Fill" : "RGB Fit")}: concurrent and incomplete capture guards, reopen, collision, substituted PNG, cancel, retry");
    }

    private static bool HasText(UIElement panel, string value) =>
        Children(panel).OfType<TextBlock>().Any(t => t.Text.Contains(value, StringComparison.Ordinal));

    private static void CheckTemporaryPdfs(string path) =>
        Require(!Directory.EnumerateFiles(Path.GetDirectoryName(path)!, ".YMMPrint-*.tmp").Any(),
            "Temporary PDF left behind");
}
