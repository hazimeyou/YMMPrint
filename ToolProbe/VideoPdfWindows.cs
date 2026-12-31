using System.Windows;
using System.Windows.Controls;

namespace YmmPrint.ToolProbe;

internal static class VideoPdfWindows
{
    // Off-screen SDK tests and application shutdown have no usable host window.
    internal static bool CanShow => Application.Current is { } app && app.Dispatcher.CheckAccess()
        && !app.Dispatcher.HasShutdownStarted && app.MainWindow is { IsLoaded: true };

    internal static Window Create(string title, FrameworkElement content, double width, double height)
    {
        var owner = Application.Current.MainWindow;
        var window = new Window
        {
            Title = title,
            Owner = owner,
            Width = Math.Min(width, SystemParameters.WorkArea.Width),
            Height = Math.Min(height, SystemParameters.WorkArea.Height),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            UseLayoutRounding = true,
            ShowInTaskbar = true,
            Content = content
        };
        window.Closed += (_, _) => window.Content = null;
        return window;
    }

    internal static void ShowResult(VideoPdfModel model, VideoPdfCapture target)
    {
        if (!CanShow) return;
        var actions = new VideoPdfActions(model, target) { Margin = new Thickness(16) };
        var scroll = new ScrollViewer { Content = actions, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var window = Create(Texts.PluginName, scroll, 500, 280);
        void Close() => window.Dispatcher.InvokeAsync(() => { if (window.IsLoaded) window.Close(); });
        window.Closing += (_, e) =>
        {
            if (model.Snapshot(target).IsSaving && !window.Dispatcher.HasShutdownStarted) e.Cancel = true;
        };
        actions.Finished += Close;
        window.Closed += (_, _) => actions.Finished -= Close;
        window.Show();
    }
}
