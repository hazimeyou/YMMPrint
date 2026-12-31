using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using static YmmPrint.ToolProbe.VideoPdfControls;

namespace YmmPrint.ToolProbe;

internal static class VideoPdfControls
{
    internal static TextBlock Label(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
    };

    internal static Button ActionButton(string name) => new()
    {
        Content = name, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 4, 6, 0)
    };

    internal static T Named<T>(T element, string id, string name) where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(element, id);
        AutomationProperties.SetName(element, name);
        return element;
    }

    internal static CheckBox Option(string text, string id, bool selected) =>
        Named(new CheckBox
        {
            Content = Label(text), IsChecked = selected, Margin = new Thickness(0, 6, 0, 0),
            VerticalContentAlignment = VerticalAlignment.Center
        }, id, text);

    internal static ComboBox Placement(PlacementMode mode) =>
        Named(new ComboBox
        {
            ItemsSource = new[] { Texts.Fit, Texts.Fill }, SelectedIndex = (int)mode,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(5, 3, 5, 3)
        }, "Placement", Texts.Placement);
}

// Standard WPF controls inherit the host palette, fonts and keyboard focus styles.
internal sealed class VideoPdfPanel : UserControl
{
    private readonly VideoPdfModel model;
    private readonly object panelId = new();
    private readonly StackPanel settingsPanel = new();

    internal VideoPdfPanel(VideoPdfModel model, string projectName, int length)
    {
        this.model = model;
        var settings = model.Bind(panelId, projectName, length);
        var panel = new StackPanel { Margin = new Thickness(8), UseLayoutRounding = true };
        panel.Children.Add(settingsPanel);

        var mode = new WrapPanel();
        var direct = Named(new RadioButton { Content = Texts.Direct, IsChecked = !settings.Manage,
            Margin = new Thickness(0, 4, 14, 4) }, "DirectMode", Texts.Direct);
        var manage = Named(new RadioButton { Content = Texts.Manage, IsChecked = settings.Manage,
            Margin = new Thickness(0, 4, 0, 4) }, "ManageMode", Texts.Manage);
        mode.Children.Add(direct);
        mode.Children.Add(manage);
        settingsPanel.Children.Add(mode);
        var explanation = Label("");
        settingsPanel.Children.Add(explanation);

        var header = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var all = ActionButton(Texts.AllFrames);
        DockPanel.SetDock(all, Dock.Right);
        header.Children.Add(all);
        var count = Label("");
        count.Margin = new Thickness(6, 0, 8, 0);
        DockPanel.SetDock(count, Dock.Right);
        header.Children.Add(count);
        var frameLabel = Label(Texts.Frames);
        frameLabel.FontWeight = FontWeights.SemiBold;
        header.Children.Add(frameLabel);
        settingsPanel.Children.Add(header);
        var frames = new TextBox
        {
            Text = settings.Input, ToolTip = Texts.FrameHelp, Margin = new Thickness(0, 4, 0, 3),
            Padding = new Thickness(5, 3, 5, 3), TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLines = 3
        };
        all.Click += (_, _) => frames.Text = "*";
        AutomationProperties.SetLabeledBy(frames, frameLabel);
        AutomationProperties.SetHelpText(frames, Texts.FrameHelp);
        settingsPanel.Children.Add(frames);
        var hint = Label(Texts.FramesExample);
        settingsPanel.Children.Add(hint);

        var placementLabel = Label(Texts.Placement);
        placementLabel.Margin = new Thickness(0, 8, 0, 4);
        placementLabel.FontWeight = FontWeights.SemiBold;
        settingsPanel.Children.Add(placementLabel);
        var placement = Placement(settings.Placement);
        settingsPanel.Children.Add(placement);
        var placementHint = Label("");
        placementHint.Margin = new Thickness(0, 3, 0, 0);
        settingsPanel.Children.Add(placementHint);
        var ink = Option(Texts.Ink, "Ink", settings.BlackInk == BlackInkMode.ExactBlackK100);
        ink.ToolTip = Texts.InkHelp;
        AutomationProperties.SetHelpText(ink, Texts.InkHelp);
        settingsPanel.Children.Add(ink);
        var automatic = Option(Texts.Automatic, "Automatic", settings.Automatic);
        settingsPanel.Children.Add(automatic);
        var safety = Label("");
        settingsPanel.Children.Add(safety);
        settingsPanel.Children.Add(Label(Texts.Memory));

        void Configure()
        {
            var fill = placement.SelectedIndex == 1;
            placementHint.Text = fill ? Texts.FillHelp : Texts.FitHelp;
            explanation.Text = manage.IsChecked == true ? Texts.ManageHelp : Texts.DirectHelp;
            safety.Text = automatic.IsChecked == true ? Texts.AutoHelp : Texts.ManualHelp;
            model.Configure(panelId, new(frames.Text, fill ? PlacementMode.Fill : PlacementMode.Fit,
                ink.IsChecked == true ? BlackInkMode.ExactBlackK100 : BlackInkMode.Rgb,
                manage.IsChecked == true, automatic.IsChecked == true));
        }
        void ValidateFrames()
        {
            try
            {
                var request = FrameSelection.ParseRequest(frames.Text);
                count.Text = request is null ? "" : request.Length == 1 ? Texts.OnePage : Messages.Format(Texts.Count, request.Length);
                var beyond = length > 0 && request?.Exceeds(length) == true;
                hint.Text = beyond ? Messages.Format(Texts.OutOfRange, length, length - 1)
                    : request is null && length > 0 ? Messages.Format(Texts.AllHint, length, length - 1)
                    : Texts.FramesExample;
                hint.FontWeight = beyond ? FontWeights.SemiBold : FontWeights.Normal;
            }
            catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException)
            {
                count.Text = "";
                hint.Text = Messages.FrameError(ex);
                hint.FontWeight = FontWeights.SemiBold;
            }
        }
        frames.TextChanged += (_, _) => { Configure(); ValidateFrames(); };
        placement.SelectionChanged += (_, _) => Configure();
        foreach (var toggle in new CheckBox[] { ink, automatic })
        {
            toggle.Checked += (_, _) => Configure();
            toggle.Unchecked += (_, _) => Configure();
        }
        manage.Checked += (_, _) => Configure();
        manage.Unchecked += (_, _) => Configure();
        Configure();
        ValidateFrames();

        panel.Children.Add(new Separator { Margin = new Thickness(0, 8, 0, 6) });
        panel.Children.Add(new VideoPdfActions(model, panelId));
        var open = ActionButton(Texts.OpenBook);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        var openError = Label("");
        open.Click += (_, _) =>
        {
            try
            {
                openError.Text = "";
                VideoPdfPages.Current.Open();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("YMMPrint manager: {0}", ex);
                openError.Text = Texts.OpenError;
            }
        };
        panel.Children.Add(openError);
        panel.Children.Add(open);
        Content = new ScrollViewer
        {
            Content = panel, MaxHeight = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        PropertyChangedEventManager.AddHandler(model, ModelChanged, string.Empty);
        Refresh();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (Dispatcher.CheckAccess()) Refresh(); else Dispatcher.BeginInvoke(Refresh);
    }

    private void Refresh() => settingsPanel.IsEnabled = model.Snapshot(panelId).Editable;
}

// Use the same save/cancel/discard code in the settings and in the modeless result.
internal sealed class VideoPdfActions : StackPanel
{
    private readonly VideoPdfModel model;
    private readonly object view;
    private readonly TextBlock status = Label("");
    private readonly Button save = ActionButton(Texts.Save);
    private readonly Button replace = ActionButton(Texts.Replace);
    private readonly Button discard = ActionButton(Texts.Discard);
    private readonly Button cancel = ActionButton(Texts.Cancel);
    private VideoPdfCapture? displayed;
    internal event Action? Finished;

    internal VideoPdfActions(VideoPdfModel model, object view)
    {
        this.model = model;
        this.view = view;
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        Children.Add(status);
        var actions = new WrapPanel();
        actions.Children.Add(save);
        actions.Children.Add(replace);
        actions.Children.Add(cancel);
        actions.Children.Add(discard);
        Children.Add(actions);
        save.Click += async (_, _) => await model.SaveAsync(view, displayed);
        replace.Click += async (_, _) => await model.SaveAsync(view, displayed, replaceApproved: true);
        discard.Click += async (_, _) =>
        {
            var target = displayed;
            if (target is null || !discard.IsEnabled) return;
            await model.DiscardAsync(view, target, () =>
                MessageBox.Show($"{Texts.Confirm}\n{target.Summary}", Texts.PluginName,
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes);
        };
        cancel.Click += (_, _) => model.CancelSave(view, displayed);
        PropertyChangedEventManager.AddHandler(model, ModelChanged, string.Empty);
        Refresh();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (Dispatcher.CheckAccess()) Refresh(); else Dispatcher.BeginInvoke(Refresh);
    }

    private void Refresh()
    {
        var state = model.Snapshot(view);
        displayed = state.Capture;
        status.Text = state.Status;
        save.Content = state.Manage ? Texts.AddPages : Texts.Save;
        var replacing = displayed?.Replacing == true;
        save.IsEnabled = state.CanSave && !replacing;
        replace.IsEnabled = state.CanSave && replacing;
        discard.IsEnabled = state.CanDiscard;
        discard.Content = state.CanDiscard && !state.CanSave ? Texts.RetryCleanup : Texts.Discard;
        cancel.IsEnabled = state.IsSaving;
        cancel.Visibility = state.IsSaving ? Visibility.Visible : Visibility.Collapsed;
        replace.Visibility = state.CanSave && replacing ? Visibility.Visible : Visibility.Collapsed;
        save.Visibility = state.CanSave && !replacing ? Visibility.Visible : Visibility.Collapsed;
        discard.Visibility = state.CanDiscard ? Visibility.Visible : Visibility.Collapsed;
        if (UIElementAutomationPeer.FromElement(status) is { } peer)
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        if (view is VideoPdfCapture target && !state.IsSaving && (state.Capture is null || (!target.HasPending && !target.HasPdfResidue)))
            Finished?.Invoke();
    }
}
