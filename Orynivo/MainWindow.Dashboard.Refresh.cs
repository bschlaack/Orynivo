using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Orynivo.Library;

namespace Orynivo;

/// <summary>Incremental session-cached Dashboard publication.</summary>
public partial class MainWindow
{
    /// <summary>Updates only the retained Dashboard history carousel.</summary>
    private Action<List<DailyHistoryEntry>, Dictionary<long, string>, HashSet<long>>? _dashboardUpdateHistory;

    private bool _dashboardReplayRefreshPending;

    /// <summary>Refreshes persisted playback history without rebuilding other Dashboard controls.</summary>
    /// <returns>The bounded history refresh operation.</returns>
    private async Task RefreshOpenDashboardHistoryAsync()
    {
        if (_currentTopLevelTag != "Dashboard" || !DashboardScrollViewer.IsVisible)
            return;
        var generation = Volatile.Read(ref _dashboardCatalogGeneration);
        var buildVersion = _dashboardBuildVersion;
        var update = _dashboardUpdateHistory;
        try
        {
            if (update is null)
            {
                // A history write can invalidate the first Dashboard load.
                await BuildDashboardAsync();
                return;
            }

            var history = await ShareDashboardRefreshAsync("recently-played", () => LoadRecentlyPlayedAsync(20));
            if (generation != Volatile.Read(ref _dashboardCatalogGeneration) ||
                buildVersion != _dashboardBuildVersion ||
                _currentTopLevelTag != "Dashboard" || !DashboardScrollViewer.IsVisible ||
                !ReferenceEquals(update, _dashboardUpdateHistory))
                return;
            update.Invoke(history.Entries, history.Thumbs, history.FavoriteTrackIds);
            var latestPlayable = history.Entries.FirstOrDefault(IsPlayableHistoryEntry);
            var replay = _dashboardSections[DashboardReplaySection];
            if (TopLevel.GetTopLevel(replay)?.FocusManager?.GetFocusedElement() is Control focused &&
                (ReferenceEquals(replay, focused) || replay.IsVisualAncestorOf(focused)))
            {
                if (!_dashboardReplayRefreshPending)
                {
                    _dashboardReplayRefreshPending = true;
                    replay.LostFocus += RetryAfterReplayFocus;
                }
                return;
            }
            void RetryAfterReplayFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
            {
                replay.LostFocus -= RetryAfterReplayFocus;
                _dashboardReplayRefreshPending = false;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = RefreshOpenDashboardHistoryAsync());
            }
            PublishDashboardSection(DashboardReplaySection, new { latestPlayable }, () =>
                DashboardBuildDirectReplay(latestPlayable));
        }
        catch (Exception)
        {
            // Keep the existing history when the catalog is temporarily unavailable.
        }
    }

    private const int DashboardHeroSection = 0;
    private const int DashboardReplaySection = 1;
    private const int DashboardMediaSection = 2;
    private const int DashboardRecommendationsSection = 3;
    private const int DashboardStatsSection = 4;
    private const int DashboardSectionCount = DashboardStatsSection + 1;

    private readonly ContentControl[] _dashboardSections =
        [new() { HorizontalContentAlignment = HorizontalAlignment.Stretch },
         new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsVisible = false },
         new() { HorizontalContentAlignment = HorizontalAlignment.Stretch },
         new() { HorizontalContentAlignment = HorizontalAlignment.Stretch },
         new() { HorizontalContentAlignment = HorizontalAlignment.Stretch }];
    private readonly string?[] _dashboardSectionFingerprints = new string?[DashboardSectionCount];
    private readonly object?[] _dashboardSectionInputs = new object?[DashboardSectionCount];
    private readonly Action?[] _dashboardSectionBuilders = new Action?[DashboardSectionCount];
    private DashboardLibrarySummary _dashboardLastSummary = new(0, 0, 0, 0);
    private readonly Dictionary<string, object> _dashboardRefreshTasks = new(StringComparer.Ordinal);

    /// <summary>Coalesces overlapping source refreshes without storing another completed catalog.</summary>
    /// <typeparam name="T">Source result type.</typeparam>
    /// <param name="phase">Fixed phase identity.</param>
    /// <param name="load">Source adapter captured on the UI thread.</param>
    /// <returns>The shared in-flight result.</returns>
    private Task<T> ShareDashboardRefreshAsync<T>(string phase, Func<Task<T>> load)
    {
        var key = $"{Volatile.Read(ref _dashboardCatalogGeneration)};{_dashboardRecommendationPeriod};" +
            $"{_dashboardRecommendationMood};{phase}";
        if (_dashboardRefreshTasks.TryGetValue(key, out var active)) return (Task<T>)active;
        var completion = new TaskCompletionSource<T>();
        _dashboardRefreshTasks[key] = completion.Task;
        _ = CompleteAsync();
        return completion.Task;
        async Task CompleteAsync()
        {
            try { completion.SetResult(await load()); }
            catch (Exception exception) { completion.SetException(exception); }
            finally
            {
                if (_dashboardRefreshTasks.TryGetValue(key, out var current) && ReferenceEquals(current, completion.Task))
                    _dashboardRefreshTasks.Remove(key);
            }
        }
    }

    /// <summary>Replaces only a changed Dashboard section, retaining unchanged controls.</summary>
    /// <param name="index">Stable section slot.</param>
    /// <param name="inputs">Transient display inputs.</param>
    /// <param name="build">Synchronous builder using the existing Dashboard panel adapter.</param>
    private void PublishDashboardSection(int index, object inputs, Action build)
    {
        var fingerprint = DashboardSectionFingerprint(inputs);
        if (_dashboardSectionFingerprints[index] == fingerprint)
            return;
        var visible = DashboardPanel;
        var staging = new StackPanel { Spacing = visible.Spacing };
        DashboardPanel = staging;
        try { build(); }
        finally { DashboardPanel = visible; }
        var focusedControl = index == DashboardRecommendationsSection &&
            _dashboardSections[index].Content is Control current
                ? current.GetVisualDescendants().OfType<Control>()
                    .FirstOrDefault(control => control.IsKeyboardFocusWithin &&
                        (control is ComboBox || control.Name is
                            "RecommendationListMode" or "RecommendationStageMode" or
                            "RecommendationStagePrevious" or "RecommendationStageNext"))?.Name
                : null;
        _dashboardSections[index].Content = staging;
        _dashboardSections[index].IsVisible = staging.Children.Count > 0;
        _dashboardSectionFingerprints[index] = fingerprint;
        _dashboardSectionInputs[index] = inputs;
        _dashboardSectionBuilders[index] = build;
        if (focusedControl is not null)
        {
            var controls = staging.GetVisualDescendants().OfType<Control>();
            var target = controls.FirstOrDefault(control => control.Name == focusedControl && control.IsEnabled);
            if (target is null && focusedControl is ("RecommendationStagePrevious" or "RecommendationStageNext"))
            {
                target = controls.OfType<RadioButton>().FirstOrDefault(control =>
                    control.IsChecked == true && control.Name is ("RecommendationListMode" or "RecommendationStageMode"));
            }
            target?.Focus(NavigationMethod.Tab);
        }
    }

    /// <summary>Fingerprints a Dashboard section's inputs and presentation settings.</summary>
    /// <param name="inputs">The data rendered by the section.</param>
    /// <returns>The current presentation fingerprint.</returns>
    private string DashboardSectionFingerprint(object inputs) =>
        ViewPreviewStore.Fingerprint(new
        {
            Data = inputs,
            _settings.Language,
            _settings.Theme,
            _dashboardTwoColumnLayout,
            _settings.ReduceMotion
        });

    /// <summary>Reflows or relocalizes retained data immediately without waiting for source refresh.</summary>
    private void RefreshDashboardPresentation()
    {
        for (var index = 0; index < _dashboardSections.Length; index++)
            if (_dashboardSectionInputs[index] is { } inputs && _dashboardSectionBuilders[index] is { } build)
                PublishDashboardSection(index, inputs, build);
    }

    /// <summary>Drops retained UI after source/profile changes, without retaining another user's data.</summary>
    private void ClearDashboardPresentationCache()
    {
        ++_dashboardBuildVersion;
        ++_dashboardRecommendationFilterVersion;
        _dashboardRecommendationLoadingOwner = null;
        _dashboardRecommendationRecoveryLoading = false;
        _dashboardRecommendationFilterLoading = false;
        _dashboardRecommendationRefreshFailed = false;
        _dashboardRecommendationRefreshPartial = false;
        _dashboardRecommendationStatus = null;
        _dashboardRecommendationRetry = null;
        _dashboardUpdateHistory = null;
        foreach (var section in _dashboardSections)
            section.Content = null;
        _dashboardSections[DashboardReplaySection].IsVisible = false;
        Array.Clear(_dashboardSectionFingerprints);
        Array.Clear(_dashboardSectionInputs);
        Array.Clear(_dashboardSectionBuilders);
        _dashboardRefreshTasks.Clear();
        _dashboardLastSummary = new(0, 0, 0, 0);
    }

    /// <summary>Clears and hides Dashboard panels that need a configured source.</summary>
    private void ResetDashboardSectionsForSetup()
    {
        ++_dashboardRecommendationFilterVersion;
        _dashboardRecommendationLoadingOwner = null;
        _dashboardRecommendationRecoveryLoading = false;
        _dashboardRecommendationFilterLoading = false;
        _dashboardRecommendationRefreshFailed = false;
        _dashboardRecommendationRefreshPartial = false;
        _dashboardRecommendationStatus = null;
        _dashboardRecommendationRetry = null;
        _dashboardUpdateHistory = null;
        for (var index = DashboardReplaySection; index < _dashboardSections.Length; index++)
        {
            _dashboardSections[index].Content = null;
            _dashboardSections[index].IsVisible = false;
            _dashboardSectionFingerprints[index] = null;
            _dashboardSectionInputs[index] = null;
            _dashboardSectionBuilders[index] = null;
        }
    }

    /// <summary>Projects album display and source identities for unchanged-section comparison.</summary>
    /// <param name="albums">Current ranked album data.</param>
    /// <returns>Transient comparable display values without connection credentials.</returns>
    private static object DashboardAlbumDisplayInputs(List<DashboardAlbum> albums) =>
        albums.Select(album => new
        {
            album.Id,
            album.Title,
            album.Artist,
            album.ArtistId,
            album.AddedAt,
            Source = album.Server?.Id,
            album.ArtworkPath,
            album.HasArtwork,
            album.IsFavorite,
            album.LogicalAlbumIds,
            Parts = album.LogicalAlbumParts?.Select(part => new { part.AlbumId, Source = part.Server?.Id })
        }).ToArray();
}
