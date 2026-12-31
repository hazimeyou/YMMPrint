using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed partial class WriterChecks
{
    private const BindingFlags Members = BindingFlags.NonPublic | BindingFlags.Instance;
    private static T Find<T>(UIElement view, string id) where T : DependencyObject =>
        Children(view).OfType<T>().Single(c => AutomationProperties.GetAutomationId(c) == id);

    // Pump the UI queue without a host window, sleeps or an Application instance.
    private static void Drain()
    {
        var loop = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => loop.Continue = false));
        Dispatcher.PushFrame(loop);
    }

    private UIElement Configure(object info, string project, int length, bool manage = false)
    {
        var panel = (UIElement)factory.GetMethod("GetVideoConfigView")!.Invoke(plugin, [project, info, length])!;
        if (manage) Find<RadioButton>(panel, "ManageMode").IsChecked = true;
        Click(Action(panel, "All frames"));
        Require(Children(panel).OfType<TextBox>().Single().Text == "*", "All frames shortcut");
        return panel;
    }

    private void Send(string path, object info, int count, Func<int, byte[]> make)
    {
        var writer = Start(path, info);
        var write = create.ReturnType.GetMethod("WriteVideo", [typeof(byte[])])!;
        var task = Task.Run(() =>
        {
            using (writer)
                for (var index = 0; index < count; index++) write.Invoke(writer, [make(index)]);
            writer.Dispose();
        });
        Require(task.Wait(TimeSpan.FromSeconds(15)), "Writer blocked on UI thread");
        Drain();
    }

    private static byte[] Solid(int index)
    {
        var data = new byte[Width * Height * 4];
        if (index == 0) Array.Fill(data, (byte)255);
        else for (int i = 3; i < data.Length; i += 4) data[i] = 255;
        return data;
    }

    internal void CheckPageWorkflow(string output)
    {
        CheckAutomaticGuards(output);
        var direct = Path.ChangeExtension(output, "auto.pdf");
        var info = NewVideo();
        var panel = Configure(info, "Full", 56);
        var input = Children(panel).OfType<TextBox>().Single();
        Require(HasText(panel, "0 through 55"), "Missing zero-based guidance");
        foreach (var request in new[] { "56", "0-56" })
        {
            input.Text = request;
            Require(HasText(panel, "last index is 55"), "Missing exclusive-end warning");
            Send(direct, info, 56, Frame);
            Require(!File.Exists(direct) && input.IsEnabled && StageFiles().Length == 0 &&
                HasText(panel, "Missing frames"), "Silently clamped an out-of-range request");
        }
        input.Text = "*";
        Send(direct, info, 0, Frame);
        Require(!File.Exists(direct) && input.IsEnabled && StageFiles().Length == 0, "Empty export accepted");
        Send(direct, info, 56, Frame);
        WaitForIdle(Action(panel, "Cancel save"));
        Require(File.Exists(direct) && input.IsEnabled && StageFiles().Length == 0, "Automatic full capture failed");

        var solid = Path.ChangeExtension(output, "solid.pdf");
        var partial = NewVideo();
        var sub = Configure(partial, "Partial", 300);
        Send(solid, partial, 2, Solid);
        Require(!File.Exists(solid) && HasText(sub, "Frames received: 2") && StageFiles().Length == 2,
            "Subrange silently published");
        Click(Action(sub, "Save PDF"));
        WaitForIdle(Action(sub, "Cancel save"));
        Require(File.Exists(solid) && StageFiles().Length == 0, "Confirmed subrange lost solid pages");
        Console.WriteLine("PASS full 56, out-of-range 56 and 0-56, empty, subrange confirmation, duplicate disposal");

        // Independent VideoInfo objects stand in for two different output dialogs.
        var huge = NewVideo();
        var hugePanel = Configure(huge, "Over manager limit", 100001, manage: true);
        Children(hugePanel).OfType<TextBox>().Single().Text = "0-100000";
        try
        {
            using var invalid = Start(Path.ChangeExtension(output, "over.pdf"), huge);
            throw new InvalidDataException("Impossible capture accepted by the manager");
        }
        catch (TargetInvocationException ex) when (ex.InnerException is ArgumentOutOfRangeException) { }
        Require(StageFiles().Length == 0, "Manager limit must precede image writes");

        var first = NewVideo();
        var one = Configure(first, "Scene A", 28, manage: true);
        Children(one).OfType<TextBox>().Single().Text = "0,0-27";
        var unused = Path.ChangeExtension(output, "placeholder.pdf");
        Send(unused, first, 28, Frame);
        Require(!File.Exists(unused) && HasText(one, "Added 29 pages") && StageFiles().Length == 28,
            "First capture not transferred or placeholder created");

        // No Window.Show: inspect the exact same control the host would display.
        var pages = plugin.GetType().Assembly.GetType("YmmPrint.ToolProbe.VideoPdfPages", true)!;
        var editor = (FrameworkElement)pages.GetProperty("Current", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var book = pages.GetProperty("Book", Members)!.GetValue(editor)!;
        var getRevision = book.GetType().GetProperty("Revision", Members)!;
        var clear = book.GetType().GetMethod("TryClear", Members)!;
        var confirmed = getRevision.GetValue(book);
        var second = NewVideo();
        var two = Configure(second, "Scene B", 28, manage: true);
        Send(unused, second, 28, i => Frame(i + 28));
        Require(!File.Exists(unused) && HasText(two, "57 total") && StageFiles().Length == 56,
            "Cross-output append failed");
        Require(clear.Invoke(book, [confirmed]) is false, "Stale clear deleted a newer capture");
        var list = Find<ListBox>(editor, "Pages");
        list.SelectedIndex = 0;
        Click(Find<Button>(editor, "Remove"));
        WaitUntil(() => list.IsEnabled);
        Require(list.Items.Count == 56 && StageFiles().Length == 56, "Removing one repeat removed shared data");
        Click(Find<Button>(editor, "Down"));
        Click(Find<Button>(editor, "Up"));
        Click(Find<Button>(editor, "Down"));
        Require(list.Items[0].ToString()!.Contains("Scene A") && list.Items[28].ToString()!.Contains("Scene B"),
            "Incorrect ordering or source label");
        var firstItem = book.GetType().GetProperty("Item", Members)!.GetValue(book, [0]);
        var thumbnail = (System.Windows.Media.Imaging.BitmapSource)pages.GetMethod("Thumbnail",
            BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [firstItem])!;
        Require(thumbnail.IsFrozen && thumbnail.PixelWidth == Width && thumbnail.PixelHeight == Height, "Invalid preview");

        var plan = Find<TextBox>(editor, "Plan");
        var save = Find<Button>(editor, "SaveParts");
        var cancel = Find<Button>(editor, "StopParts");
        var name = Path.GetFileNameWithoutExtension(output);
        string Part(int i) => Path.ChangeExtension(output, $"part{i}.pdf");
        var split = $"1-20={name}.part1.pdf\n21-40={name}.part2\n41-56={name}.part3.pdf";
        var ink = Find<CheckBox>(editor, "Ink");
        ink.IsChecked = true;
        Find<ComboBox>(editor, "Placement").SelectedIndex = 1;
        foreach (var invalid in new[] { "0-1=x", "1-57=x", "1-2=../x", "1=NUL.pdf", "2-1=x", "1=x\n2=X.pdf", "1=x:y" })
        {
            plan.Text = invalid;
            Click(save);
            WaitForIdle(cancel);
            Require(HasText(editor, "Use first-last") && save.IsEnabled, $"Invalid plan accepted: {invalid}");
        }
        plan.Text = split;
        using (var sentinel = new FileStream(Part(3), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read,
            4096, FileOptions.DeleteOnClose))
        {
            sentinel.WriteByte(188);
            sentinel.Flush();
            Click(save);
            WaitForIdle(cancel);
            sentinel.Position = 0;
            Require(!File.Exists(Part(1)) && !File.Exists(Part(2)) && sentinel.Length == 1 &&
                sentinel.ReadByte() == 188 && HasText(editor, "A file or folder already"), "Preflight collision");
        }
        var before = Fingerprints();
        // A valid replacement PNG must not silently enter a new document.
        var originalPath = (string)firstItem!.GetType().GetProperty("Path")!.GetValue(firstItem)!;
        var original = File.ReadAllBytes(originalPath);
        try
        {
            File.WriteAllBytes(originalPath, File.ReadAllBytes(StageFiles().First(p => p != originalPath)));
            Click(save);
            WaitForIdle(cancel);
            Require(!File.Exists(Part(1)) && HasText(editor, "Image or PDF validation failed"),
                "Changed split source passed integrity check");
            CheckTemporaryPdfs(output);
        }
        finally { File.WriteAllBytes(originalPath, original); }
        CheckBetweenFiles(book, output);
        CheckSplitReplacement(book, output);
        var visibility = DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(Button));
        void Stop(object? sender, EventArgs args) { if (cancel.Visibility == Visibility.Visible) Click(cancel); }
        visibility.AddValueChanged(cancel, Stop);
        try { Click(save); WaitForIdle(cancel); }
        finally { visibility.RemoveValueChanged(cancel, Stop); }
        Require(HasText(editor, "Save canceled") && !File.Exists(Part(1)) && before.SequenceEqual(Fingerprints()),
            "Canceled split published or lost input");
        Click(save);
        WaitForIdle(cancel);
        Require(Enumerable.Range(1, 3).All(i => File.Exists(Part(i))) && before.SequenceEqual(Fingerprints()),
            "Split failed or released pages prematurely");
        CheckTemporaryPdfs(output);
        Require(clear.Invoke(book, [getRevision.GetValue(book)]) is true && StageFiles().Length == 0,
            "Clear leaked staged images");
        // Two exports can have the same project and relative index but different source pixels.
        foreach (int frame in new[] { 0, 1 })
        {
            var infoAgain = NewVideo();
            _ = Configure(infoAgain, "Same", 1, manage: true);
            Send(unused, infoAgain, 1, _ => Frame(frame));
        }
        list.SelectedIndex = 0;
        var image = Children(editor).OfType<Image>().Single();
        image.Source = thumbnail; // Offscreen: no visible Window, no actual preview event.
        Click(Find<Button>(editor, "Remove"));
        WaitUntil(() => list.IsEnabled);
        Require(list.Items.Count == 1 && list.SelectedIndex == 0 && image.Source is null &&
            StageFiles().Length == 1, "Stale preview or removal of wrong capture");
        Click(Find<Button>(editor, "Remove"));
        WaitUntil(() => list.IsEnabled);
        Require(list.Items.Count == 0 && StageFiles().Length == 0, "Last page leaked images");
        Console.WriteLine("PASS same-label removal, thumbnail invalidation and last-owner cleanup");
        Console.WriteLine("PASS two outputs, repeat removal, reorder, preview, stale clear, 7 invalid plans, collision, cancel and 20+20+16 retry");
    }

    private void CheckAutomaticGuards(string output)
    {
        var info = NewVideo();
        var panel = Configure(info, "Safety", 1);
        var path = Path.ChangeExtension(output, "blocked.pdf");
        var write = create.ReturnType.GetMethod("WriteVideo", [typeof(byte[])])!;
        using (var writer = Start(path, info))
        {
            write.Invoke(writer, [Frame(0)]);
            try
            {
                write.Invoke(writer, [new byte[2]]);
                throw new InvalidDataException("Unexpected short frame accepted");
            }
            catch (TargetInvocationException ex) when (ex.InnerException is InvalidDataException) { }
        }
        Drain();
        Require(!File.Exists(path) && StageFiles().Length == 0, "Faulted writer published a full-length capture");

        // Exercise the real confirmation boundary without ever opening a dialog.
        var model = panel.GetType().GetField("model", Members)!.GetValue(panel)!;
        var id = panel.GetType().GetField("panelId", Members)!.GetValue(panel);
        var discard = model.GetType().GetMethod("DiscardAsync", Members)!;
        void Discard()
        {
            var target = model.GetType().GetField("capture", Members)!.GetValue(model);
            bool asked = false;
            Func<bool> prompt = () =>
            {
                asked = true;
                Drain(); // A queued completion must not publish behind the discard question.
                return true;
            };
            var task = (Task)discard.Invoke(model, [id, target, prompt])!;
            WaitUntil(() => task.IsCompleted);
            Require(asked && task.IsCompletedSuccessfully && !File.Exists(path) && StageFiles().Length == 0,
                "Discard race or leaked data");
        }
        using (var writer = Start(path, info)) write.Invoke(writer, [Frame(0)]);
        Discard();

        var cancel = Action(panel, "Cancel save");
        var visibility = DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(Button));
        void Stop(object? sender, EventArgs args) { if (cancel.Visibility == Visibility.Visible) Click(cancel); }
        visibility.AddValueChanged(cancel, Stop);
        try { Send(path, info, 1, Frame); WaitForIdle(cancel); }
        finally { visibility.RemoveValueChanged(cancel, Stop); }
        Require(!File.Exists(path) && StageFiles().Length == 1 && HasText(panel, "Save canceled"),
            "Automatic PDF save did not honor cancellation");
        Discard();

        _ = Configure(info, "Safety", 0);
        Send(path, info, 1, Frame);
        var latest = (UIElement)factory.GetMethod("GetVideoConfigView")!.Invoke(plugin, ["Safety", info, 1])!;
        Require(!File.Exists(path) && !Action(latest, "All frames").IsEnabled && HasText(latest, "Frames received: 1"), "Unknown length auto-committed");
        id = latest.GetType().GetField("panelId", Members)!.GetValue(latest);
        Discard();
        CheckTemporaryPdfs(output);
        Console.WriteLine("PASS invalid frame, nested discard, automatic cancellation, unknown length and reopen");
    }

    private static void CheckSplitReplacement(object book, string output)
    {
        // Never prompt on the real desktop. Inject the user's decisions at the same
        // boundary as the page manager's dispatcher callback.
        var method = book.GetType().GetMethod("SaveAsync", Members)!;
        var args = method.GetParameters();
        var directory = Path.GetDirectoryName(output)!;
        var first = Path.ChangeExtension(output, "replace-part1.pdf");
        var last = Path.ChangeExtension(output, "replace-part2.pdf");
        var added = Path.ChangeExtension(output, "new-part.pdf");
        var plan = $"1={Path.GetFileName(added)}\n1={Path.GetFileName(first)}\n2={Path.GetFileName(last)}";
        byte[] seed = [.. File.ReadAllBytes(output), 10, 32, 10];
        CreateFixture(first, seed);
        CreateFixture(last, seed);
        var completed = new List<string>();
        var asked = new List<string>();
        Task Run(string decision)
        {
            completed.Clear();
            asked.Clear();
            Func<string, Task<bool>> confirm = path =>
            {
                Require(completed.Count == 0 && !Path.Exists(added), "Part written before all approvals");
                asked.Add(path);
                if (path == last && decision == "change") File.AppendAllText(first, " ");
                return Task.FromResult(path != last || decision != "decline");
            };
            var task = (Task)method.Invoke(book, [directory, plan,
                Enum.Parse(args[2].ParameterType, "Fit"), Enum.Parse(args[3].ParameterType, "Rgb"),
                CancellationToken.None, new Action<string>(completed.Add), new Action<Exception>(ex => throw ex), confirm])!;
            WaitUntil(() => task.IsCompleted);
            Require(asked.SequenceEqual([first, last]), "Replacement approval missing or reused");
            CheckReplacementCleanup(output);
            return task;
        }
        Require(Run("decline").IsCanceled && completed.Count == 0 && !Path.Exists(added) &&
            File.ReadAllBytes(first).SequenceEqual(seed) && File.ReadAllBytes(last).SequenceEqual(seed),
            "Declining the last replacement changed the batch");
        Require(Run("change").Exception?.InnerException is IOException && completed.Count == 0 &&
            !Path.Exists(added) && File.ReadAllBytes(first).Length == seed.Length + 1 &&
            File.ReadAllBytes(last).SequenceEqual(seed), "Changed file during consent went unnoticed");
        var saved = Run("allow");
        if (saved.Exception is not null) throw saved.Exception;
        Require(saved.IsCompletedSuccessfully && completed.SequenceEqual([added, first, last]) &&
            !File.ReadAllBytes(first).SequenceEqual(seed) && !File.ReadAllBytes(last).SequenceEqual(seed),
            "Approved split failed");
        Console.WriteLine("PASS split replacements: refuse last, detect edit during confirmation, retry with fresh approvals");
    }

    private static void CheckBetweenFiles(object book, string output)
    {
        // Stop deterministically at a commit boundary and attempt concurrent edits.
        using var cts = new CancellationTokenSource();
        var method = book.GetType().GetMethod("SaveAsync", Members)!;
        var args = method.GetParameters();
        var first = Path.ChangeExtension(output, "checkpoint.pdf");
        var second = Path.ChangeExtension(output, "never.pdf");
        var ranges = $"1={Path.GetFileName(first)}\n2={Path.GetFileName(second)}";
        var completed = new List<string>();
        Action<string> afterFirst = path =>
        {
            completed.Add(path);
            var revision = book.GetType().GetProperty("Revision", Members)!.GetValue(book);
            Require(book.GetType().GetMethod("TryClear", Members)!.Invoke(book, [revision]) is false,
                "Clear permitted during save");
            try
            {
                book.GetType().GetMethod("Move", Members)!.Invoke(book, [0, 1]);
                throw new InvalidDataException("Move permitted during save");
            }
            catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { }
            cts.Cancel();
        };
        var task = (Task)method.Invoke(book, [Path.GetDirectoryName(output), ranges,
            Enum.Parse(args[2].ParameterType, "Fit"), Enum.Parse(args[3].ParameterType, "Rgb"),
            cts.Token, afterFirst, new Action<Exception>(ex => throw ex),
            new Func<string, Task<bool>>(_ => throw new InvalidOperationException("Unexpected replacement"))])!;
        WaitUntil(() => task.IsCompleted);
        Require(task.IsCanceled, "Split save ignored cancellation");
        Require(completed.Count == 1 && Path.GetFullPath(first) == completed[0] &&
            File.Exists(first) && !Path.Exists(second), "Partial commit lost or second PDF leaked");
        CheckTemporaryPdfs(output);
        Console.WriteLine("PASS manager cap, changed image, concurrent edit rejection, cancel after first committed PDF");
    }
}
