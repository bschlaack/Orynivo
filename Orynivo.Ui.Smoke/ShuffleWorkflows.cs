using System.Reflection;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Orynivo.Audio;
using Orynivo.Library;
using Orynivo.Localization;

namespace Orynivo.Ui.Smoke;

/// <summary>Checks real shuffle controls and queue navigation without audio preparation or devices.</summary>
internal static class ShuffleWorkflows
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>Exercises mode refresh, duplicate exclusion, exhaustion and replay history on synthetic queues.</summary>
    internal static void Run()
    {
        var window = new MainWindow();
        object Get(string name) => typeof(MainWindow).GetField(name, Private)!.GetValue(window)!;
        void Set(string name, object value) => typeof(MainWindow).GetField(name, Private)!.SetValue(window, value);
        object? Call(string name) => typeof(MainWindow).GetMethod(name, Private)!.Invoke(window, null);
        var refreshes = 0;
        Set("_gaplessQueueRefresh", new GaplessQueueRefreshCoordinator(
            () => { refreshes++; return false; }, () => null,
            () => throw new InvalidOperationException("Unexpected audio preparation."),
            _ => true, () => true));
        var button = window.FindControl<ToggleButton>("ShuffleButton")!;
        var toggle = (IToggleProvider)ControlAutomationPeer.CreatePeerForElement(button)!;
        Check(toggle.ToggleState == ToggleState.Off, "Shuffle did not initially announce off.");
        foreach (var tag in new[] { "GenreCloud", "Tracks", "Albums", "Favorites", "Queue", "Playlist:synthetic", "Plex:synthetic" })
        {
            Set("_currentTopLevelTag", tag);
            toggle.Toggle();
            Check((bool)Get("_shuffleEnabled") && toggle.ToggleState == ToggleState.On,
                "Shuffle control did not enable and announce the mode.");
            toggle.Toggle();
            Check(!(bool)Get("_shuffleEnabled") && toggle.ToggleState == ToggleState.Off,
                "Shuffle control did not disable and announce the mode.");
        }
        Check(refreshes == 14, "Shuffle control omitted the prepared-output refresh.");
        var queue = (IList<PlaylistItem>)Get("_queue");
        queue.Clear();
        foreach (var path in new[] { "synthetic-a.flac", "synthetic-a.flac", "synthetic-b.flac", "synthetic-c.flac" })
            queue.Add(new PlaylistItem(path));
        Set("_queueIndex", 0);
        Call("ResetQueuePlaybackState");
        var build = typeof(MainWindow).GetMethod("BuildGaplessPlaybackItems", Private)!;
        var sequential = (IReadOnlyList<GaplessPlaybackItem>)build.Invoke(window, [queue[0].FilePath, true])!;
        Check(sequential.Count == 4, "Sequential preparation lost queued occurrences.");
        var played = (HashSet<string>)Get("_playedQueuePaths");
        played.Add(queue[0].FilePath);
        toggle.Toggle();
        var shuffled = (IReadOnlyList<GaplessPlaybackItem>)build.Invoke(window, [queue[0].FilePath, true])!;
        Check(shuffled.Count == 1 && shuffled[0].FilePath == queue[0].FilePath,
            "Shuffle preparation retained sequential successors.");
        var visited = new HashSet<string> { queue[0].FilePath };
        while ((bool)Call("TryMoveToNextQueueIndex")!)
        {
            var path = queue[(int)Get("_queueIndex")].FilePath;
            Check(visited.Add(path), "Shuffle repeated an already played or duplicate path.");
            played.Add(path);
        }
        Check(visited.Count == 3 && !(bool)Call("HasNextQueueItem")!, "Shuffle did not exhaust distinct tracks.");
        Check((bool)Call("TryMoveToPreviousQueueIndex")!, "Shuffle history lost Previous.");
        Check((bool)Call("HasNextQueueItem")!, "Automatic advancement lost forward shuffle history.");
        Check((bool)Call("TryMoveToNextQueueIndex")!, "Shuffle history lost Next after Previous.");
        Check(!(bool)Call("TryMoveToNextQueueIndex")!, "Shuffle restarted an exhausted queue.");
        Console.WriteLine("PASS: shuffle refreshes output across views and preserves distinct-track history");

        button.ApplyTemplate();
        var frame = button.GetVisualDescendants().OfType<Border>().Single(item => item.Name == "Bd");
        var resources = Avalonia.Application.Current!.Resources;
        try
        {
            foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
            {
                ThemeManager.Apply(theme);
                Check(Equals(frame.Background, resources["AppAccentSoftBrush"]) &&
                    Equals(frame.BorderBrush, resources["AppAccentBrush"]),
                    $"Active Shuffle did not use the accent resources in {theme}.");
                toggle.Toggle();
                Check(Equals(frame.Background, resources["AppTransportButtonBrush"]) &&
                    frame.BorderThickness == default,
                    $"Inactive Shuffle did not return to the transport style in {theme}.");
                toggle.Toggle();
            }
        }
        finally { ThemeManager.Apply(AppTheme.Dark); }

        var favorite = window.FindControl<Button>("NowPlayingFavoriteButton")!;
        var favoritePeer = ControlAutomationPeer.CreatePeerForElement(favorite)!;
        try
        {
            foreach (var language in Enum.GetValues<Language>())
            {
                LocalizationManager.Apply(language);
                foreach (var state in new[] { false, true })
                {
                    Set("_currentTrackIsFavorite", state);
                    Call("UpdateNowPlayingFavoriteButton");
                    var expected = state ? LocalizationManager.Current.BulkUnfavorite :
                        LocalizationManager.Current.MarkAsFavorite;
                    Check(favoritePeer.GetName() == expected && Equals(ToolTip.GetTip(favorite), expected),
                        $"Now-playing favorite label disagrees with state in {language}.");
                }
            }
        }
        finally { LocalizationManager.Apply(Language.English); }
        Console.WriteLine("PASS: now-playing favorite action announces the current action in all languages");
    }

    /// <summary>Rejects a failed synthetic workflow invariant.</summary>
    /// <param name="condition">Whether the invariant holds.</param>
    /// <param name="message">Fixed diagnostic text.</param>
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
