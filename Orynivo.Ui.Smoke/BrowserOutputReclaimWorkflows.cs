using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Orynivo.Library;
using Orynivo.Localization;

namespace Orynivo.Ui.Smoke;

/// <summary>Checks remote-output selection and detached resume decisions without starting playback or any device.</summary>
internal static class BrowserOutputReclaimWorkflows
{
    /// <summary>Uses the production picker and resume decision with an unshown window and synthetic source state.</summary>
    internal static void Run()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new MainWindow();
        void Set(string name, object? value) => typeof(MainWindow).GetField(name, flags)!.SetValue(window, value);
        object? Call(string name, params object[] args) => typeof(MainWindow).GetMethod(name, flags)!.Invoke(window, args);
        var settings = (AppSettings)typeof(MainWindow).GetField("_settings", flags)!.GetValue(window)!;
        var originalProfiles = settings.OutputProfiles!.ToArray();
        var savedName = settings.SelectedOutputProfileName;
        Set("_browserAudioClientId", Guid.NewGuid().ToString("N"));
        Call("RefreshOutputPickerSelection");
        var picker = window.FindControl<ComboBox>("OutputPickerComboBox")!;
        if (picker.SelectedItem is not OutputProfile selected || selected.Name != LocalizationManager.Current.BrowserAudioOutput ||
            originalProfiles.Contains(selected) || !settings.OutputProfiles.SequenceEqual(originalProfiles) || settings.SelectedOutputProfileName != savedName)
            throw new InvalidOperationException("Remote output was not presented as a transient selected device.");
        var radio = new RadioStationRecord(1, "fixture", "Synthetic station", "https://example.invalid/audio", null, null, "DE", "MP3", 128, null);
        var type = typeof(MainWindow).GetNestedType("BrowserOutputResume", BindingFlags.NonPublic)!;
        var source = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null, args: ["synthetic-source", radio, null, TimeSpan.FromSeconds(37), false], culture: null)!;
        Set("_browserOutputResume", source);
        var resume = Call("GetOutputResumeForSelection", true, true)!;
        if (resume is null || (TimeSpan)type.GetProperty("Position")!.GetValue(resume)! != TimeSpan.FromSeconds(37) ||
            !ReferenceEquals(type.GetProperty("Radio")!.GetValue(resume), radio) || (bool)type.GetProperty("WasPaused")!.GetValue(resume)!)
            throw new InvalidOperationException("Closed browser lost its source/position or failed to resume local playback.");
        if (Call("GetOutputResumeForSelection", false, true) is not null)
            throw new InvalidOperationException("Unrelated native selection revived browser context.");
        // Idle Stop is permitted here: there is no attached player or preparation.
        Call("StopPlayback");
        if (Call("GetOutputResumeForSelection", true, true) is not null)
            throw new InvalidOperationException("Explicit Stop retained a browser resume offer.");
        Set("_browserAudioClientId", null);
        Call("RefreshOutputPickerSelection");
        if (picker.SelectedItem is not OutputProfile native || !originalProfiles.Contains(native))
            throw new InvalidOperationException("Native output could not be selected after remote mode.");
        Console.WriteLine("PASS: transient remote device picker, detached source/position resume and idle Stop isolation; no playback or devices.");
        CheckSettingsLabels(window, settings);
        CheckTransportLayout(window);
    }

    /// <summary>Checks narrow transport layout with the resume action appearing and disappearing.</summary>
    /// <param name="window">Unshown window that owns the transport header.</param>
    private static void CheckTransportLayout(MainWindow window)
    {
        var header = window.FindControl<Grid>("TransportControlsHeaderGrid")!;
        var actions = window.FindControl<StackPanel>("TransportActionPanel")!;
        var playback = window.FindControl<StackPanel>("PlaybackControlsPanel")!;
        var resume = window.FindControl<Button>("ResumePositionButton")!;
        var parent = (Grid)header.Parent!;
        var index = parent.Children.IndexOf(header);
        var originalVisibility = resume.IsVisible;
        parent.Children.RemoveAt(index);
        var host = new Window { Width = 480, Height = 180, Content = header };
        try
        {
            host.Show();
            foreach (var scale in new[] { 1d, 2d })
            {
                host.SetRenderScaling(scale);
                CheckLayout(480, false, false);
                CheckLayout(330, false, false);
                CheckLayout(330, true, true);
                CheckLayout(300, true, true);
                CheckLayout(330, false, false);
                CheckLayout(480, true, false);
            }
        }
        finally
        {
            host.Content = null;
            host.Close();
            resume.IsVisible = originalVisibility;
            parent.Children.Insert(index, header);
        }
        Console.WriteLine("PASS: transport actions reflow without overlap when Resume appears at narrow widths");

        void CheckLayout(double width, bool showResume, bool stacked)
        {
            host.Width = width;
            resume.IsVisible = showResume;
            Dispatcher.UIThread.RunJobs();
            var actionOrigin = actions.TranslatePoint(default, header)!.Value;
            var playbackOrigin = playback.TranslatePoint(default, header)!.Value;
            var fits = stacked
                ? actionOrigin.Y >= playbackOrigin.Y + playback.Bounds.Height
                : playbackOrigin.X >= actionOrigin.X + actions.Bounds.Width + 11;
            if (Math.Abs(header.Bounds.Width - width) > 1 ||
                Grid.GetRow(actions) != (stacked ? 1 : 0) || !fits ||
                playbackOrigin.X + playback.Bounds.Width > width + 1 ||
                actionOrigin.X + actions.Bounds.Width > width + 1)
                throw new InvalidOperationException($"Transport groups overlap or overflow at {width} DIP.");
        }
    }

    /// <summary>Checks compiled MCP fields and transport picker names across runtime language changes.</summary>
    /// <param name="window">Unshown window that owns the transport pickers.</param>
    /// <param name="settings">Isolated synthetic settings for the MCP controls.</param>
    private static void CheckSettingsLabels(MainWindow window, AppSettings settings)
    {
        var view = new SettingsView(settings);
        var host = window.FindControl<ContentControl>("SettingsViewHost")!;
        host.Content = view;
        var port = view.FindControl<NumericUpDown>("McpServerPortNumericUpDown")!;
        var token = view.FindControl<TextBox>("McpAccessTokenTextBox")!;
        var equalizer = window.FindControl<ComboBox>("EqPickerComboBox")!;
        var output = window.FindControl<ComboBox>("OutputPickerComboBox")!;
        var equalizerSettings = window.FindControl<Button>("EqPickerSettingsButton")!;
        var outputSettings = window.FindControl<Button>("OutputPickerSettingsButton")!;
        try
        {
            foreach (var language in Enum.GetValues<Language>())
            {
                LocalizationManager.Apply(language);
                var strings = LocalizationManager.Current;
                CheckName(port, strings.McpServerPort);
                CheckName(token, strings.McpAccessToken);
                CheckName(equalizer, strings.Equalizer);
                CheckName(output, strings.OutputProfile);
                CheckName(equalizerSettings, strings.EqualizerSettings);
                CheckName(outputSettings, strings.AudioOutputSettings);
                if (!Equals(ToolTip.GetTip(equalizerSettings), strings.EqualizerSettings) ||
                    !Equals(ToolTip.GetTip(outputSettings), strings.AudioOutputSettings) ||
                    strings.EqualizerSettings == strings.AudioOutputSettings)
                    throw new InvalidOperationException($"Picker Settings actions are ambiguous in {language}.");
            }
        }
        finally
        {
            view.Deactivate();
            host.Content = null;
            LocalizationManager.Apply(settings.Language);
        }
        Console.WriteLine("PASS: MCP settings and transport pickers have distinct localized automation names");

        static void CheckName(Control control, string expected)
        {
            var actual = ControlAutomationPeer.CreatePeerForElement(control)?.GetName();
            if (string.IsNullOrWhiteSpace(expected) ||
                actual != expected)
                throw new InvalidOperationException($"Incorrect automation name on {control.Name}.");
        }
    }
}
