using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Orynivo.Controls;
using Orynivo.Localization;
using Orynivo.Mcp;

namespace Orynivo.Ui.Smoke;

/// <summary>Checks recoverable MCP start errors and keyboard access to playback actions.</summary>
internal static class PlaybackAndMcpAccessibilityWorkflows
{
    /// <summary>Uses the compiled controls and isolated loopback without playing media.</summary>
    internal static void Run()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new MainWindow();
        var settings = (AppSettings)typeof(MainWindow).GetField("_settings", flags)!.GetValue(window)!;
        var view = new SettingsView(settings);
        var settingsHost = window.FindControl<ContentControl>("SettingsViewHost")!;
        settingsHost.Content = view;
        var server = (McpServerService)typeof(MainWindow).GetField("_mcpServer", flags)!.GetValue(window)!;
        var bridge = (McpPlayerBridge)typeof(MainWindow).GetField("_mcpBridge", flags)!.GetValue(window)!;
        var savedPolicy = bridge.DisabledTools;
        var obstruction = new TcpListener(IPAddress.Loopback, 0);
        try
        {
            obstruction.Start();
            var pendingPort = ((IPEndPoint)obstruction.LocalEndpoint).Port;
            var portField = view.FindControl<NumericUpDown>("McpServerPortNumericUpDown")!;
            var enableField = view.FindControl<CheckBox>("McpServerEnabledCheckBox")!;
            var motionField = view.FindControl<CheckBox>("ReduceMotionCheckBox")!;
            var originalMotion = settings.ReduceMotion;
            var originalPort = settings.McpServerPort;
            portField.Value = pendingPort;
            enableField.IsChecked = true;
            motionField.IsChecked = !originalMotion;
            var apply = typeof(MainWindow).GetMethod("ApplySettingsAsync", flags)!;
            var badge = view.FindControl<StatusBadge>("McpStatusBadge")!;
            var notice = view.FindControl<TextBlock>("McpServerStatusTextBlock")!;
            var rejected = (Task<bool>)apply.Invoke(window, [view])!;
            Finish(rejected);
            var persisted = new SettingsStore().Load();
            Check(!rejected.Result && !settings.McpServerEnabled && settings.McpServerPort == originalPort &&
                settings.ReduceMotion == originalMotion && !persisted.McpServerEnabled &&
                persisted.McpServerPort == originalPort && persisted.ReduceMotion == originalMotion &&
                ReferenceEquals(bridge.DisabledTools, savedPolicy),
                "A failed MCP start applied or saved pending settings.");
            Check(!server.IsRunning && badge.State == StatusBadgeState.Warning &&
                notice.IsVisible && notice.Text == LocalizationManager.Current.McpServerStartFailed &&
                AutomationProperties.GetHelpText(portField) == notice.Text,
                "An occupied MCP port did not publish the failure state.");
            CheckMcpErrorLayout(view, notice);
            obstruction.Stop();
            var tryStart = typeof(MainWindow).GetMethod("TryStartPendingMcpServerAsync", flags)!;
            var retry = (Task<bool>)tryStart.Invoke(window, [view, pendingPort, false, string.Empty])!;
            Finish(retry);
            Check(retry.Result && server.IsRunning && badge.State == StatusBadgeState.Ok && !notice.IsVisible,
                "Retry did not clear the MCP failure after the port became available.");

            settings.McpServerEnabled = true;
            settings.McpServerPort = pendingPort;
            obstruction.Start();
            portField.Value = ((IPEndPoint)obstruction.LocalEndpoint).Port;
            var rejectedReplacement = (Task<bool>)apply.Invoke(window, [view])!;
            Finish(rejectedReplacement);
            Check(!rejectedReplacement.Result && server.IsRunning && server.Port == pendingPort &&
                badge.State == StatusBadgeState.Ok && notice.IsVisible,
                "A failed MCP replacement did not restore the previously running endpoint.");
        }
        finally
        {
            obstruction.Stop();
            Finish(server.StopAsync());
            bridge.DisabledTools = savedPolicy;
            view.Deactivate();
            settingsHost.Content = null;
        }

        var output = window.FindControl<Button>("OutputDeviceLockButton")!;
        var outputPeer = ControlAutomationPeer.CreatePeerForElement(output)!;
        typeof(MainWindow).GetField("_audioDeviceExplicitlyReleased", flags)!.SetValue(window, true);
        typeof(MainWindow).GetField("_releasedOutputPath", flags)!.SetValue(window, "synthetic-track");
        typeof(MainWindow).GetMethod("UpdateOutputDeviceLockButton", flags)!.Invoke(window, null);
        Check(output.IsEnabled && outputPeer.GetName() == LocalizationManager.Current.ReacquireOutputDevice &&
            Equals(ToolTip.GetTip(output), outputPeer.GetName()), "Output recovery name disagrees with its action.");

        var cover = window.FindControl<Button>("NowPlayingArtworkBorder")!;
        var parent = (Grid)cover.Parent!;
        var index = parent.Children.IndexOf(cover);
        parent.Children.RemoveAt(index);
        var host = new Window { Width = 260, Height = 220, Content = cover };
        try
        {
            host.Show();
            Dispatcher.UIThread.RunJobs();
            var peer = ControlAutomationPeer.CreatePeerForElement(cover)!;
            Check(peer.GetName() == LocalizationManager.Current.NowPlayingCoverActions &&
                cover.Focus(NavigationMethod.Tab) && ReferenceEquals(cover.Flyout, cover.ContextFlyout),
                "Cover actions lack a shared named keyboard and pointer menu.");
            var focusRing = cover.GetVisualDescendants().OfType<Border>().Single(item => item.Name == "CoverFocusRing");
            Check(focusRing.BorderBrush is not null && focusRing.Opacity == 1, "The cover lost its keyboard focus ring.");
            Press(Key.Enter, PhysicalKey.Enter);
            Check(cover.Flyout is MenuFlyout { IsOpen: true }, "Enter did not open the cover menu.");
            var menu = (MenuFlyout)cover.Flyout!;
            Check(menu.Items.OfType<MenuItem>().All(item => !item.IsEnabled),
                "Idle cover actions offered unavailable targets.");
            Press(Key.Escape, PhysicalKey.Escape);
            Check(cover.Flyout is MenuFlyout { IsOpen: false } &&
                ReferenceEquals(host.FocusManager!.GetFocusedElement(), cover),
                "Escape did not close the menu and restore focus to the cover.");
            Press(Key.Space, PhysicalKey.Space);
            Check(cover.Flyout is MenuFlyout { IsOpen: true }, "Space did not open the cover menu.");
            menu.Hide();
            typeof(MainWindow).GetField("_currentAlbumId", flags)!.SetValue(window, 123L);
            Press(Key.Enter, PhysicalKey.Enter);
            var actions = menu.Items.OfType<MenuItem>().ToDictionary(item => item.Name!);
            Check(actions["NowPlayingCoverAlbumAction"].IsEnabled &&
                actions["NowPlayingCoverSearchAction"].IsEnabled && !actions["NowPlayingCoverArtistAction"].IsEnabled,
                "The cover menu did not reflect the available local album.");
        }
        finally
        {
            cover.Flyout?.Hide();
            host.Content = null;
            host.Close();
            parent.Children.Insert(index, cover);
        }
        Console.WriteLine("PASS: MCP port failure/retry, output recovery name, and cover menu keyboard focus");

        void Press(Key key, PhysicalKey physicalKey)
        {
            host.KeyPress(key, RawInputModifiers.None, physicalKey, null);
            host.KeyRelease(key, RawInputModifiers.None, physicalKey, null);
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>Checks that a narrow port group keeps the wrapped error directly below the field.</summary>
    /// <param name="view">The compiled settings view.</param>
    /// <param name="notice">The visible synthetic MCP startup error.</param>
    private static void CheckMcpErrorLayout(SettingsView view, TextBlock notice)
    {
        var group = view.FindControl<StackPanel>("McpPortSettingsGroup")!;
        var port = view.FindControl<NumericUpDown>("McpServerPortNumericUpDown")!;
        var parent = (StackPanel)group.Parent!;
        var index = parent.Children.IndexOf(group);
        parent.Children.RemoveAt(index);
        var host = new Window { Width = 220, Height = 200, Content = group };
        try
        {
            host.Show();
            host.SetRenderScaling(2);
            Dispatcher.UIThread.RunJobs();
            Check(ReferenceEquals(notice.Parent, port.Parent) &&
                notice.Bounds.Y >= port.Bounds.Bottom && notice.Bounds.Height > 0 &&
                notice.Bounds.Bottom <= group.Bounds.Height + 1 &&
                notice.Bounds.Height + 1 >= notice.DesiredSize.Height,
                "The MCP error was separated from its port or clipped at narrow width.");
        }
        finally
        {
            host.Content = null;
            host.Close();
            parent.Children.Insert(index, group);
        }
    }

    /// <summary>Pumps asynchronous work on the owning headless dispatcher.</summary>
    /// <param name="task">The bounded operation to complete.</param>
    private static void Finish(Task task)
    {
        var timer = Stopwatch.StartNew();
        while (!task.IsCompleted && timer.Elapsed < TimeSpan.FromSeconds(15))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Check(task.IsCompleted, "MCP lifecycle check timed out.");
        task.GetAwaiter().GetResult();
    }

    /// <summary>Reports a failed workflow invariant.</summary>
    /// <param name="condition">The invariant to verify.</param>
    /// <param name="message">A credential-free diagnostic.</param>
    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
