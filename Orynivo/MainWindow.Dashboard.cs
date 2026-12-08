using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Reactive;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using AvaloniaEllipse = Avalonia.Controls.Shapes.Ellipse;
using AvaloniaPath = Avalonia.Controls.Shapes.Path;
using Orynivo.Audio;
using Orynivo.Controls;
using Orynivo.Library;
using Orynivo.Localization;
using Orynivo.Streaming;
using Windows.Media;

namespace Orynivo;

/// <summary>Dashboard entry, incremental section refresh and shared card rendering.</summary>
public partial class MainWindow : Window
{
    // ------------------------------------------------------------------
    // Dashboard
    // ------------------------------------------------------------------

    /// <summary>Selectable time window for the dashboard listening-statistics cards.</summary>
    private enum StatsPeriod
    {
        /// <summary>All recorded playback history.</summary>
        AllTime,
        /// <summary>Playback since the start of the current calendar year.</summary>
        ThisYear,
        /// <summary>Playback since the start of the current calendar month.</summary>
        ThisMonth,
        /// <summary>Playback within the last 30 days.</summary>
        Last30Days,
        /// <summary>Playback within the last 7 days.</summary>
        Last7Days
    }

    /// <summary>Selectable history window for album recommendations.</summary>
    private enum RecommendationPeriod
    {
        /// <summary>Playback within the last seven days.</summary>
        LastWeek,
        /// <summary>Playback within the last thirty days.</summary>
        LastMonth,
        /// <summary>All recorded playback history.</summary>
        AllTime
    }

    /// <summary>Optional mood bias applied to recommendation candidates.</summary>
    private enum RecommendationMood
    {
        /// <summary>No mood bias.</summary>
        All,
        /// <summary>Prefer calm, lower-tempo music.</summary>
        Relaxed,
        /// <summary>Prefer driving, higher-tempo music.</summary>
        Energetic,
        /// <summary>Prefer bright and upbeat genres.</summary>
        Happy,
        /// <summary>Prefer reflective and melancholic genres.</summary>
        Melancholic
    }

    private RecommendationPeriod _dashboardRecommendationPeriod = RecommendationPeriod.LastMonth;
    private RecommendationMood _dashboardRecommendationMood;
    private int _dashboardRecommendationStageIndex;
    private Action? _dashboardGreetingDensityUpdate;

    private sealed record DashboardRecommendationCandidate(
        DashboardAlbum Album,
        string? Genres,
        double? AverageBpm);

    private int _dashboardCatalogGeneration;

    /// <summary>Collects one Dashboard build's sanitized phase durations.</summary>
    /// <param name="buildVersion">Monotonic build identifier used to recognize superseded loads.</param>
    private sealed class DashboardBuildMetrics(int buildVersion)
    {
        private readonly object _sync = new();
        private readonly Stopwatch _total = Stopwatch.StartNew();
        private readonly Dictionary<string, long> _phases = new(StringComparer.Ordinal);

        /// <summary>Measures an asynchronous Dashboard phase.</summary>
        /// <typeparam name="T">Phase result type.</typeparam>
        /// <param name="name">Stable non-sensitive phase name.</param>
        /// <param name="action">Asynchronous work to execute.</param>
        /// <returns>The phase result.</returns>
        public async Task<T> MeasureAsync<T>(string name, Func<Task<T>> action)
        {
            var timer = Stopwatch.StartNew();
            try { return await action(); }
            finally { Set(name, timer.ElapsedMilliseconds); }
        }

        /// <summary>Measures a synchronous Dashboard phase.</summary>
        /// <param name="name">Stable non-sensitive phase name.</param>
        /// <param name="action">Work to execute.</param>
        public void Measure(string name, Action action)
        {
            var timer = Stopwatch.StartNew();
            try { action(); }
            finally { Set(name, timer.ElapsedMilliseconds); }
        }

        /// <summary>Adds an independently measured duration to a phase.</summary>
        /// <param name="name">Stable non-sensitive phase name.</param>
        /// <param name="elapsedMilliseconds">Elapsed whole milliseconds.</param>
        public void Record(string name, long elapsedMilliseconds)
        {
            lock (_sync)
                _phases[name] = _phases.GetValueOrDefault(name) + elapsedMilliseconds;
        }

        private void Set(string name, long elapsedMilliseconds)
        {
            lock (_sync)
                _phases[name] = elapsedMilliseconds;
        }

        /// <summary>Writes the completed timing summary.</summary>
        /// <param name="outcome">Completed, superseded, or incomplete state.</param>
        /// <param name="serverCount">Number of configured remote libraries.</param>
        public void Complete(string outcome, int serverCount)
        {
            _total.Stop();
            string phases;
            lock (_sync)
            {
                phases = string.Join(' ', _phases
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => $"{pair.Key}={pair.Value}ms"));
            }
            DashboardPerformanceLog.Write(
                $"build={buildVersion} outcome={outcome} total={_total.ElapsedMilliseconds}ms " +
                $"servers={serverCount} {phases}".TrimEnd());
        }
    }

    private async Task ShowDashboardAsync()
    {
        ContentTitleTextBlock.Text = LocalizationManager.Current.Dashboard;
        var now = DateTime.Now;
        if (_dashboardYear == 0)
        {
            _dashboardYear = now.Year;
            _dashboardMonth = now.Month;
        }

        // Re-flow the calendar/genre columns when the window crosses the
        // two-column width threshold; only rebuilds on an actual layout change.
        if (!_dashboardResizeHooked)
        {
            _dashboardResizeHooked = true;
            DashboardScrollViewer.SizeChanged += DashboardScrollViewer_OnSizeChanged;
        }

        await BuildDashboardAsync();
    }

    private async void DashboardScrollViewer_OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        // Only the main dashboard re-flows its two-column stats layout; the
        // full-page "show all" views share this surface but must not be replaced.
        if (!DashboardScrollViewer.IsVisible || _currentTopLevelTag != "Dashboard")
            return;
        _dashboardGreetingDensityUpdate?.Invoke();
        _dashboardMediaDensityUpdate?.Invoke();
        if (ComputeDashboardTwoColumn() == _dashboardTwoColumnLayout)
            return;
        await BuildDashboardAsync();
    }

    /// <summary>Decides whether the calendar and top-genre blocks fit side by side.</summary>
    /// <returns><see langword="true"/> when the dashboard is wide enough for two columns.</returns>
    private bool ComputeDashboardTwoColumn()
    {
        var width = DashboardScrollViewer.Bounds.Width;
        if (width < 1)
            width = Bounds.Width - 260; // sidebar + margins fallback before first layout
        return width >= 980;
    }

    /// <summary>Shows retained sections immediately and refreshes independent data in the background.</summary>
    /// <returns>A task completing after all section refreshes settle.</returns>
    private async Task BuildDashboardAsync()
    {
        if (_currentTopLevelTag != "Dashboard" || !DashboardScrollViewer.IsVisible)
            return;
        var buildVersion = ++_dashboardBuildVersion;
        var generation = Volatile.Read(ref _dashboardCatalogGeneration);
        var previewVersion = Volatile.Read(ref _previewConfigurationVersion);
        var previewIdentity = ViewPreviewIdentity();
        var rootRequest = _topLevelViewLoads.CaptureCurrent();
        var restoreContext = _navigationRestores.Context;
        bool CanPublish() => buildVersion == _dashboardBuildVersion &&
            generation == Volatile.Read(ref _dashboardCatalogGeneration) &&
            _topLevelViewLoads.IsCurrent(rootRequest) &&
            (restoreContext is null || _navigationRestores.IsCurrent(restoreContext)) &&
            _currentTopLevelTag == "Dashboard" && DashboardScrollViewer.IsVisible;
        var metrics = new DashboardBuildMetrics(buildVersion);
        var visiblePanel = _dashboardRootPanel ?? DashboardPanel;
        DashboardPanel = visiblePanel;
        _dashboardRootPanel = visiblePanel;
        _dashboardTwoColumnLayout = ComputeDashboardTwoColumn();
        // Show all pages reuse this panel; reattach the retained slots.
        if (visiblePanel.Children.Count != _dashboardSections.Length ||
            !ReferenceEquals(visiblePanel.Children[0], _dashboardSections[DashboardHeroSection]))
        {
            visiblePanel.Children.Clear();
            foreach (var section in _dashboardSections)
                visiblePanel.Children.Add(section);
        }
        var hasConfiguredSources = HasConfiguredLibrarySources;
        if (hasConfiguredSources)
        {
            RefreshDashboardPresentation();
        }
        else
        {
            ResetDashboardSectionsForSetup();
            _dashboardLastSummary = new(0, 0, 0, 0);
        }
        DashboardScrollViewer.Opacity = 1;
        PublishDashboardSection(DashboardHeroSection, new { Summary = _dashboardLastSummary, Hour = DateTime.Now.Hour, HasSources = hasConfiguredSources },
            () => DashboardBuildGreeting(_dashboardLastSummary));

        // A fresh profile has no useful catalog or listening panels to show.
        // Keep the responsive setup hero interactive without starting empty
        // local, remote, history, recommendation, or statistics reads.
        if (!hasConfiguredSources)
        {
            metrics.Complete("no-sources", (_settings.OrynivoServers ?? []).Count);
            return;
        }

        // Yield before source admission so even a cold visit paints its hero.
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { },
            Avalonia.Threading.DispatcherPriority.Background);
        if (!CanPublish()) return;
        var since = StatsPeriodSinceUnix(_dashboardStatsPeriod);
        var year = _dashboardYear;
        var month = _dashboardMonth;
        var period = _dashboardStatsPeriod;
        var statsKey = $"dashboard-stats;{period};{year};{month}";
        var recommendationKey = $"dashboard-recommendations;{_dashboardRecommendationPeriod};{_dashboardRecommendationMood}";
        await RestoreDashboardPreviewAsync(previewIdentity, statsKey, recommendationKey, CanPublish);
        if (!CanPublish()) return;
        var recentAlbumsTask = ShareDashboardRefreshAsync("recent-albums",
            () => metrics.MeasureAsync("recent-albums", () => LoadRecentAlbumsAsync(metrics: metrics)));
        var recommendationsTask = ShareDashboardRefreshAsync("recommendations",
            () => metrics.MeasureAsync("recommendations", () => LoadDashboardRecommendationsAsync(metrics)));
        var recentlyPlayedTask = metrics.MeasureAsync("recently-played", () => LoadRecentlyPlayedAsync(20));
        var localSummaryTask = Task.Run(() =>
        {
            using var db = AudioDatabase.OpenDefault();
            return (Summary: db.GetDashboardLibrarySummary(), Keys: db.GetArtistsLite()
                .Select(artist => ArtistNameNormalizer.CreateComparisonKey(artist.Artist))
                .ToHashSet(StringComparer.Ordinal));
        });
        var remoteSummaryTask = ShareDashboardRefreshAsync("remote-summary",
            () => ResolveDashboardRemoteLibrarySummaryAsync(metrics));
        var statsTask = metrics.MeasureAsync("statistics", () => Task.Run(() =>
        {
            using var db = AudioDatabase.OpenDefault();
            var total = db.GetTotalListeningSeconds(since);
            double previous = 0;
            if (since is long currentStart)
            {
                var span = Math.Max(1, DateTimeOffset.Now.ToUnixTimeSeconds() - currentStart);
                previous = db.GetTotalListeningSeconds(currentStart - span, currentStart);
            }
            return new PreviewStats(db.GetCalendarData(year, month), db.GetTopGenres(10, since),
                db.GetTopAlbums(10, since), db.GetTopArtists(10, since),
                total, previous, db.GetListeningTrend(since, DashboardListeningBucketCount(period)));
        }));

        void PublishStats()
        {
            if (!CanPublish() || !statsTask.IsCompletedSuccessfully) return;
            var stats = statsTask.Result;
            PublishDashboardSection(DashboardStatsSection, new { stats, period, year, month, Summary = _dashboardLastSummary }, () =>
                DashboardBuildStatsSection(stats.Calendar, stats.Genres, stats.Albums, stats.Artists,
                    stats.Total, stats.Previous, stats.Trend, _dashboardLastSummary));
        }
        async Task RefreshStatsAsync()
        {
            var stats = await statsTask;
            if (!CanPublish()) return;
            PublishStats();
            SaveViewPreview(previewIdentity, statsKey, stats with
            {
                Albums = stats.Albums.Select(album => album with
                { Path = PreviewSafePath(album.Path), ThumbPath = PreviewSafePath(album.ThumbPath) }).ToList(),
                Artists = stats.Artists.Select(artist => artist with { Path = PreviewSafePath(artist.Path) }).ToList()
            }, previewVersion);
        }
        async Task RefreshSummaryAsync()
        {
            await Task.WhenAll(localSummaryTask, remoteSummaryTask);
            if (!CanPublish()) return;
            var local = localSummaryTask.Result;
            var remote = remoteSummaryTask.Result;
            local.Keys.UnionWith(remote.ArtistKeys);
            _dashboardLastSummary = local.Summary with
            {
                AlbumCount = local.Summary.AlbumCount + remote.AlbumCount,
                TrackCount = local.Summary.TrackCount + remote.TrackCount,
                ArtistCount = local.Keys.Count,
                FavoriteCount = local.Summary.FavoriteCount + remote.FavoriteCount
            };
            PublishDashboardSection(DashboardHeroSection, new { Summary = _dashboardLastSummary, Hour = DateTime.Now.Hour, HasSources = hasConfiguredSources },
                () => DashboardBuildGreeting(_dashboardLastSummary));
            PublishStats();
            SaveViewPreview(previewIdentity, "dashboard-summary", _dashboardLastSummary, previewVersion);
        }
        async Task RefreshRecommendationsAsync()
        {
            try
            {
                var albums = await recommendationsTask;
                if (!CanPublish()) return;
                _dashboardRecommendationRefreshFailed = false;
                PublishDashboardSection(DashboardRecommendationsSection, new
                {
                    Albums = DashboardAlbumDisplayInputs(albums),
                    _dashboardRecommendationPeriod,
                    _dashboardRecommendationMood,
                    _settings.DashboardRecommendationStageView
                },
                    () => DashboardBuildRecommendations(albums));
                SaveViewPreview(previewIdentity, recommendationKey, SavePreviewAlbums(albums), previewVersion);
            }
            catch (Exception)
            {
                if (CanPublish())
                {
                    _dashboardRecommendationRefreshFailed = true;
                    if (_dashboardSections[DashboardRecommendationsSection].Content is null)
                        PublishDashboardSection(DashboardRecommendationsSection,
                            new { RecommendationRefreshFailed = true },
                            () => DashboardBuildRecommendations([], hasCompletedResult: false));
                }
                throw;
            }
            finally
            {
                if (CanPublish())
                    SetRecommendationFilterLoading(false);
            }
        }
        async Task RefreshReplayAsync()
        {
            var history = await recentlyPlayedTask;
            if (!CanPublish()) return;
            var latestPlayable = history.Entries.FirstOrDefault(IsPlayableHistoryEntry);
            PublishDashboardSection(DashboardReplaySection, new { latestPlayable }, () =>
                DashboardBuildDirectReplay(latestPlayable));
        }
        async Task RefreshMediaAsync()
        {
            await Task.WhenAll(recentAlbumsTask, recentlyPlayedTask);
            if (!CanPublish()) return;
            var history = recentlyPlayedTask.Result;
            var albums = recentAlbumsTask.Result;
            PublishDashboardSection(DashboardMediaSection, new { history, Albums = DashboardAlbumDisplayInputs(albums) }, () =>
                DashboardBuildMediaOverview(history.Entries, history.Thumbs, history.FavoriteTrackIds, albums));
            SaveViewPreview(previewIdentity, "dashboard-media", new PreviewMedia(
                history.Entries.Select(entry => entry with { Path = PreviewSafePath(entry.Path) ?? string.Empty }).ToList(),
                history.Thumbs.Where(pair => PreviewSafePath(pair.Value) is not null)
                    .ToDictionary(pair => pair.Key, pair => pair.Value),
                history.FavoriteTrackIds, SavePreviewAlbums(albums)), previewVersion);
        }
        // Each section settles independently; one failed refresh preserves its old content.
        async Task ObserveAsync(Task refresh)
        {
            try { await refresh; }
            catch (Exception) { metrics.Record("section-refresh-failed", 0); }
        }
        await Task.WhenAll(ObserveAsync(RefreshStatsAsync()), ObserveAsync(RefreshSummaryAsync()),
            ObserveAsync(RefreshRecommendationsAsync()), ObserveAsync(RefreshReplayAsync()),
            ObserveAsync(RefreshMediaAsync()));
        metrics.Complete(CanPublish() ? "completed" : "superseded", (_settings.OrynivoServers ?? []).Count);
    }

    /// <summary>
    /// Loads the most recent, path-de-duplicated playback-history entries together
    /// with local album thumbnail paths, shared by the dashboard strip and the
    /// full "recently played" view.
    /// </summary>
    /// <param name="count">Maximum number of distinct entries to return.</param>
    /// <returns>The de-duplicated entries and their album thumbnail paths.</returns>
    private static Task<(List<DailyHistoryEntry> Entries, Dictionary<long, string> Thumbs, HashSet<long> FavoriteTrackIds)> LoadRecentlyPlayedAsync(int count) =>
        Task.Run(() =>
        {
            using var db = AudioDatabase.OpenDefault();
            // Over-fetch so de-duplication by path can still fill the requested count.
            var history = db.GetRecentHistory(count * 4);
            var deduped = new List<DailyHistoryEntry>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in history)
            {
                if (seenPaths.Add(entry.Path))
                    deduped.Add(entry);
                if (deduped.Count >= count)
                    break;
            }

            // Older history rows can predate the stored track/artist/album IDs.
            // Resolve those local paths in one database query so every card in
            // the full history view receives the same navigation targets as the
            // most recent entries.
            var localRows = db.GetTrackListByPaths(deduped.Select(entry => entry.Path))
                .ToDictionary(track => track.Path, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < deduped.Count; index++)
            {
                var entry = deduped[index];
                if (!localRows.TryGetValue(entry.Path, out var track))
                    continue;
                deduped[index] = entry with
                {
                    TrackId = entry.TrackId ?? track.Id,
                    ArtistId = entry.ArtistId ?? track.ArtistId,
                    AlbumId = entry.AlbumId ?? track.AlbumId
                };
            }

            var localTrackIds = deduped
                .Where(entry => entry.TrackId is long)
                .Select(entry => entry.TrackId!.Value)
                .Distinct()
                .ToList();
            var thumbs = db.GetAlbumsByTrackIds(localTrackIds)
                .Where(album => !string.IsNullOrEmpty(album.ThumbnailPath))
                .GroupBy(album => album.Id)
                .ToDictionary(group => group.Key, group => group.First().ThumbnailPath!);
            var favoriteTrackIds = db.GetTrackListByIds(localTrackIds)
                .Where(track => track.IsFavorite)
                .Select(track => track.Id)
                .ToHashSet();
            return (deduped, thumbs, favoriteTrackIds);
        });

    /// <summary>Opens the full-page "recently added" view, preserving Back navigation.</summary>
    /// <returns>A task representing the asynchronous navigation.</returns>
    private async Task ShowAllRecentAlbumsAsync()
    {
        PushCurrentNavigationState();
        ResetDrilldownState(clearNavigationHistory: false);
        await ShowTopLevelViewAsync("RecentAlbumsAll");
    }

    /// <summary>Opens the full-page "recently played" view, preserving Back navigation.</summary>
    /// <returns>A task representing the asynchronous navigation.</returns>
    private async Task ShowAllRecentlyPlayedAsync()
    {
        PushCurrentNavigationState();
        ResetDrilldownState(clearNavigationHistory: false);
        await ShowTopLevelViewAsync("RecentlyPlayedAll");
    }

    /// <summary>Builds the full-page grid of up to 200 recently added albums.</summary>
    /// <returns>A task representing the asynchronous build.</returns>
    private async Task BuildAllRecentAlbumsViewAsync()
    {
        DashboardPanel.Children.Clear();
        _calendarInner = null;
        SearchTextBox.IsVisible = false;

        var albums = await LoadRecentAlbumsAsync(100);
        DashboardPanel.Children.Add(DashboardCreateSectionHeader(LocalizationManager.Current.RecentAlbums));
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        var template = FindResource<IDataTemplate>("AlbumArtworkCardTemplate");
        if (template is not null)
            foreach (var album in albums)
                wrap.Children.Add(BuildRecentAlbumCard(album, template));
        DashboardPanel.Children.Add(wrap);
        ContentCountTextBlock.Text = LocalizationManager.FormatEntryCount(albums.Count);
    }

    /// <summary>Builds the full-page grid of up to 200 recently played entries.</summary>
    /// <returns>A task representing the asynchronous build.</returns>
    private async Task BuildAllRecentlyPlayedViewAsync()
    {
        DashboardPanel.Children.Clear();
        _calendarInner = null;
        SearchTextBox.IsVisible = false;

        var (entries, thumbs, favorites) = await LoadRecentlyPlayedAsync(100);
        DashboardPanel.Children.Add(DashboardCreateSectionHeader(LocalizationManager.Current.RecentlyPlayed));
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var entry in entries)
            wrap.Children.Add(BuildRecentlyPlayedCard(entry, thumbs, favorites, expandedSpacing: true));
        DashboardPanel.Children.Add(wrap);
        ContentCountTextBlock.Text = LocalizationManager.FormatEntryCount(entries.Count);
    }

    /// <summary>Builds the personal greeting hero shown at the top of the dashboard.</summary>
    /// <param name="summary">Current source-aware library counter values.</param>
    private void DashboardBuildGreeting(DashboardLibrarySummary summary)
    {
        _dashboardGreetingDensityUpdate = null;
        var hour = DateTime.Now.Hour;
        var greeting = hour switch
        {
            >= 5 and < 12 => LocalizationManager.Current.GreetingMorning,
            >= 12 and < 18 => LocalizationManager.Current.GreetingAfternoon,
            _ => LocalizationManager.Current.GreetingEvening
        };

        var hero = new Border
        {
            Background = FindResource<IBrush>("DashboardHeroBackgroundBrush"),
            CornerRadius = new CornerRadius(16),
            ClipToBounds = true,
        };
        var heroLayers = new Grid();
        heroLayers.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(16),
            IsHitTestVisible = false
        });
        var heroContent = new Border
        {
            Margin = new Thickness(3),
            Background = FindResource<IBrush>("DashboardHeroBackgroundBrush"),
            CornerRadius = new CornerRadius(13),
            ClipToBounds = true,
            Padding = new Thickness(24, 20)
        };

        const double greetingWidth = 430;
        const double groupGap = 16;
        const double statGap = 8;
        var content = new StackPanel { Spacing = groupGap, VerticalAlignment = VerticalAlignment.Center };
        var hasSources = HasConfiguredLibrarySources;
        var intro = new StackPanel { Spacing = 5 };
        TextBlock? welcomeOverline = null;
        if (hasSources)
        {
            welcomeOverline = new TextBlock
            {
                Text = LocalizationManager.Current.DashboardWelcomeBack,
                FontSize = ResolveFontSize("FontSizeMeta"),
                FontWeight = FontWeight.Bold,
                LetterSpacing = 1.8,
                Foreground = new SolidColorBrush(Color.Parse("#78A8EA"))
            };
            intro.Children.Add(welcomeOverline);
        }
        intro.Children.Add(new TextBlock
        {
            Text = hasSources ? $"{greeting}  👋" : LocalizationManager.Current.LibrarySetupTitle,
            FontSize = ResolveFontSize("FontSizeHeadline"),
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap
        });
        var greetingHint = new TextBlock
        {
            Text = hasSources ? LocalizationManager.Current.DashboardHeroHint : LocalizationManager.Current.LibraryEmptyHint,
            FontSize = ResolveFontSize("FontSizeBody"),
            Foreground = new SolidColorBrush(Color.Parse("#C3D1E7")),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = greetingWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
            TextAlignment = TextAlignment.Left
        };
        intro.Children.Add(greetingHint);
        content.Children.Add(intro);

        if (!hasSources)
        {
            var setupActions = new WrapPanel { ItemSpacing = 10, LineSpacing = 10 };
            var foldersButton = DashboardHeroButton(
                LocalizationManager.Current.LibrarySetupAddFolders, primary: true);
            foldersButton.Classes.Add("setupAction");
            AutomationProperties.SetName(foldersButton,
                LocalizationManager.Current.LibrarySetupAddFolders);
            foldersButton.Click += LibrarySetupButton_OnClick;
            setupActions.Children.Add(foldersButton);

            var serverButton = DashboardHeroButton(
                LocalizationManager.Current.LibrarySetupConnectServer, primary: false);
            serverButton.Classes.Add("setupAction");
            AutomationProperties.SetName(serverButton,
                LocalizationManager.Current.LibrarySetupConnectServer);
            serverButton.Click += LibraryServerSetupButton_OnClick;
            setupActions.Children.Add(serverButton);

            var outputButton = DashboardHeroButton(
                LocalizationManager.Current.OutputDevice, primary: false);
            outputButton.Classes.Add("setupAction");
            AutomationProperties.SetName(outputButton,
                LocalizationManager.Current.OutputDevice);
            outputButton.Click += OutputPickerSettingsButton_OnClick;
            setupActions.Children.Add(outputButton);
            content.Children.Add(setupActions);
        }
        else
        {
            var actions = new WrapPanel { ItemSpacing = 10, LineSpacing = 10 };
            var randomButton = DashboardHeroButton(LocalizationManager.Current.DashboardRandomPlayback, primary: true);
            randomButton.Click += DashboardRandomPlayback_OnClick;
            actions.Children.Add(randomButton);
            var infiniteMixButton = DashboardHeroButton(LocalizationManager.Current.InfiniteMixStart, primary: false);
            infiniteMixButton.Click += InfiniteMixButton_OnClick;
            actions.Children.Add(infiniteMixButton);
            var queueButton = DashboardHeroButton(LocalizationManager.Current.UpNext, primary: false);
            queueButton.Click += async (_, e) =>
            {
                e.Handled = true;
                await DashboardNavigateAsync("Queue");
            };
            actions.Children.Add(queueButton);
            content.Children.Add(actions);
        }

        if (hasSources)
        {
            var stats = new WrapPanel
            {
                ItemSpacing = statGap,
                LineSpacing = statGap,
                VerticalAlignment = VerticalAlignment.Center
            };
            (Geometry Icon, int Count, string Label, Color Accent)[] values =
            [
                (FindResource<Geometry>("IconAlbum")!, summary.AlbumCount, LocalizationManager.Current.Albums, Color.Parse("#C56CFF")),
                (FindResource<Geometry>("IconTrack")!, summary.TrackCount, LocalizationManager.Current.Tracks, Color.Parse("#20D9E8")),
                (FindResource<Geometry>("IconArtist")!, summary.ArtistCount, LocalizationManager.Current.Artists, Color.Parse("#4FD58A")),
                (FindResource<Geometry>("IconFavorite")!, summary.FavoriteCount, LocalizationManager.Current.Favorites, Color.Parse("#FF806C"))
            ];
            var statDensityUpdates = new List<Action<bool, double>>();
            for (var i = 0; i < values.Length; i += 2)
            {
                var pair = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = statGap
                };
                for (var j = i; j < i + 2; j++)
                {
                    var (icon, count, label, accent) = values[j];
                    var tile = DashboardBuildHeroStatTile(icon, count, label, accent, out var updateDensity);
                    statDensityUpdates.Add(updateDensity);
                    pair.Children.Add(tile);
                }
                stats.Children.Add(pair);
            }
            var layout = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                RowDefinitions = new RowDefinitions("Auto,Auto"),
                ColumnSpacing = groupGap
            };
            Grid.SetColumnSpan(content, 2);
            Grid.SetColumnSpan(stats, 2);
            Grid.SetRow(stats, 1);
            stats.Margin = new Thickness(0, groupGap, 0, 0);
            layout.Children.Add(content);
            layout.Children.Add(stats);

            // Use the hero's inner width, after sidebar, scrollbar and padding.
            var sideBySideWidth = greetingWidth + groupGap
                + values.Length * DashboardHeroStatTileWidth + (values.Length - 1) * statGap;
            var compact = false;
            void ApplyDensity()
            {
                compact = DashboardScrollViewer.Bounds.Height is > 0 and < 510;
                heroContent.Padding = compact
                    ? new Thickness(24, 6)
                    : new Thickness(24, 20);
                content.Spacing = compact ? 6 : groupGap;
                // A short viewport prioritizes music over the summary. Four
                // narrow counters use one row where their labels still fit;
                // very narrow windows retain the two-pair wrapping fallback.
                var compactCounters = compact && layout.Bounds.Width >= 380
                    && layout.Bounds.Width < sideBySideWidth;
                var tileWidth = compactCounters
                    ? Math.Floor((layout.Bounds.Width - 16 - (values.Length - 1) * statGap) / values.Length)
                    : DashboardHeroStatTileWidth;
                foreach (var updateDensity in statDensityUpdates)
                    updateDensity(compactCounters, tileWidth);
                greetingHint.IsVisible = !compact;
                if (welcomeOverline is not null)
                    welcomeOverline.IsVisible = !compact;

                if (Grid.GetRow(stats) != 0)
                    stats.Margin = new Thickness(0, compact ? 8 : groupGap, 0, 0);
            }

            _dashboardGreetingDensityUpdate = ApplyDensity;
            ApplyDensity();
            layout.SizeChanged += (_, e) =>
            {
                ApplyDensity();
                var sideBySide = e.NewSize.Width >= sideBySideWidth;
                if (sideBySide == (Grid.GetRow(stats) == 0))
                    return;

                Grid.SetColumnSpan(content, sideBySide ? 1 : 2);
                Grid.SetColumnSpan(stats, sideBySide ? 1 : 2);
                Grid.SetColumn(stats, sideBySide ? 1 : 0);
                Grid.SetRow(stats, sideBySide ? 0 : 1);
                stats.Margin = sideBySide
                    ? default
                    : new Thickness(0, compact ? 8 : groupGap, 0, 0);
            };
            heroContent.Child = layout;
        }
        else
        {
            heroContent.Child = content;
        }
        heroLayers.Children.Add(heroContent);
        hero.Child = heroLayers;
        DashboardPanel.Children.Add(hero);
    }

    private Button DashboardHeroButton(string text, bool primary)
    {
        var button = new Button
        {
            Content = text,
            MinHeight = 36,
            Padding = new Thickness(18, 8),
            FontSize = ResolveFontSize("FontSizeCaption"),
            FontWeight = FontWeight.SemiBold,
            Foreground = primary ? FindResource<IBrush>("AppAccentTextBrush") : Brushes.White,
            Background = primary ? FindResource<IBrush>("AppAccentBrush") : new SolidColorBrush(Color.FromArgb(0x35, 0x08, 0x17, 0x2A)),
            BorderBrush = primary ? FindResource<IBrush>("AppAccentBrush") : new SolidColorBrush(Color.Parse("#53658D")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        return button;
    }

    private const double DashboardHeroStatTileWidth = 148;

    /// <summary>Builds a library counter with a tinted navigation icon and localized category.</summary>
    /// <param name="icon">Shared navigation geometry for the library category.</param>
    /// <param name="value">Current number of matching library entries.</param>
    /// <param name="label">Localized category name.</param>
    /// <param name="accent">Category-specific icon and badge color.</param>
    /// <param name="updateDensity">Receives the typed callback for compact mode and tile width.</param>
    /// <returns>The counter tile, whose layout can adapt to a short viewport.</returns>
    private Border DashboardBuildHeroStatTile(
        Geometry icon, int value, string label, Color accent,
        out Action<bool, double> updateDensity)
    {
        var tileContent = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8
        };
        var stack = new StackPanel
        {
            Spacing = 3,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        var iconBadge = new Border
        {
            Width = 32,
            Height = 32,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(16),
            Background = new SolidColorBrush(Color.FromArgb(0x28, accent.R, accent.G, accent.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, accent.R, accent.G, accent.B)),
            BorderThickness = new Thickness(1),
            Child = new AvaloniaPath
            {
                Data = icon,
                Width = 20,
                Height = 20,
                Stretch = Stretch.Uniform,
                Stroke = new SolidColorBrush(accent),
                StrokeThickness = 1.7,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        tileContent.Children.Add(iconBadge);
        var countText = new TextBlock
        {
            Text = value.ToString("N0", CultureInfo.CurrentCulture),
            FontSize = ResolveFontSize("FontSizeTitle"),
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White
        };
        stack.Children.Add(countText);
        var categoryText = new TextBlock
        {
            Text = label,
            FontSize = ResolveFontSize("FontSizeCaption"),
            Foreground = new SolidColorBrush(Color.Parse("#AFC0D8")),
            TextWrapping = TextWrapping.Wrap
        };
        stack.Children.Add(categoryText);
        Grid.SetColumn(stack, 1);
        tileContent.Children.Add(stack);
        var tile = new Border
        {
            Width = DashboardHeroStatTileWidth,
            MinHeight = 64,
            Padding = new Thickness(10, 8),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0xB5, 0x0B, 0x1A, 0x2B)),
            BorderBrush = new SolidColorBrush(Color.Parse("#29415D")),
            BorderThickness = new Thickness(1),
            Child = tileContent
        };
        updateDensity = (compactCounters, tileWidth) =>
        {
            tile.Width = tileWidth;
            tile.MinHeight = compactCounters ? 52 : 64;
            tile.Padding = compactCounters ? new Thickness(8, 4) : new Thickness(10, 8);
            if (compactCounters && stack.Children.Contains(countText))
            {
                stack.Children.Remove(countText);
                tileContent.Children.Add(countText);
            }
            else if (!compactCounters && tileContent.Children.Contains(countText))
            {
                tileContent.Children.Remove(countText);
                stack.Children.Insert(0, countText);
            }
            iconBadge.Width = iconBadge.Height = compactCounters ? 24 : 32;
            iconBadge.HorizontalAlignment = compactCounters
                ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
            Grid.SetColumn(countText, 1);
            Grid.SetRow(countText, 0);
            countText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(stack, compactCounters ? 0 : 1);
            Grid.SetRow(stack, compactCounters ? 1 : 0);
            Grid.SetColumnSpan(stack, compactCounters ? 2 : 1);
            stack.HorizontalAlignment = compactCounters
                ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            stack.Spacing = compactCounters ? 0 : 3;
            countText.FontSize = ResolveFontSize(
                compactCounters ? "FontSizeBodyStrong" : "FontSizeTitle");
            categoryText.TextAlignment = compactCounters ? TextAlignment.Center : TextAlignment.Left;
            countText.TextAlignment = TextAlignment.Left;
        };
        return tile;
    }

    private void DashboardAddSectionHeader(string title, bool calendarNav = false) =>
        DashboardPanel.Children.Add(DashboardCreateSectionHeader(title, calendarNav));

    /// <summary>Builds a dashboard section header with an accent underline and optional month navigation.</summary>
    /// <param name="title">Section title text.</param>
    /// <param name="calendarNav">Whether to include the previous/next month buttons.</param>
    /// <param name="showAllAction">Optional "show all" action rendered as a right-aligned link.</param>
    /// <returns>The header control, ready to be inserted into a dashboard column.</returns>
    private Control DashboardCreateSectionHeader(
        string title,
        bool calendarNav = false,
        Action? showAllAction = null)
    {
        var container = new StackPanel();

        var grid = new Grid { Margin = new Thickness(0, 24, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (calendarNav)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }

        var tb = new TextBlock
        {
            Text = title,
            FontSize = ResolveFontSize("FontSizeSubtitle"),
            FontWeight = FontWeight.SemiBold,
            Foreground = FindResource<IBrush>("AppPrimaryTextBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(tb, 0);
        grid.Children.Add(tb);

        if (showAllAction is not null)
        {
            var showAll = new Button
            {
                Content = $"{LocalizationManager.Current.ShowAll} →",
                FontSize = ResolveFontSize("FontSizeCaption"),
                FontWeight = FontWeight.SemiBold,
                Foreground = FindResource<IBrush>("AppAccentBrush"),
                Theme = FindResource<ControlTheme>("EntityLinkButtonTheme"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            showAll.Click += (_, e) =>
            {
                e.Handled = true;
                showAllAction();
            };
            Grid.SetColumn(showAll, 1);
            grid.Children.Add(showAll);
        }

        if (calendarNav)
        {
            var prev = CreateCalNavButton("◀");
            var next = CreateCalNavButton("▶");
            prev.Click += CalendarPrev_OnClick;
            next.Click += CalendarNext_OnClick;
            Grid.SetColumn(prev, 2);
            Grid.SetColumn(next, 3);
            grid.Children.Add(prev);
            grid.Children.Add(next);
        }

        container.Children.Add(grid);
        container.Children.Add(new Border
        {
            Height = 3,
            Width = 34,
            Background = FindResource<IBrush>("AppAccentBrush"),
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 14)
        });
        return container;
    }

    private Button CreateCalNavButton(string symbol)
    {
        return new Button
        {
            Content = symbol,
            FontSize = 13,
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(4, 0, 0, 0),
            Background = FindResource<IBrush>("AppButtonBrush"),
            Foreground = FindResource<IBrush>("AppPrimaryTextBrush"),
            BorderBrush = FindResource<IBrush>("AppGridLineBrush"),
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center
        };
    }
}



