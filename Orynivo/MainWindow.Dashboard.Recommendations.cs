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

/// <summary>
/// Dashboard catalog snapshots, recommendation ranking, and the recommendation stage.
/// </summary>
public partial class MainWindow : Window
{
    private bool _dashboardRecommendationFilterLoading;
    private bool _dashboardRecommendationRefreshFailed;
    private bool _dashboardRecommendationRefreshPartial;
    /// <summary>Keeps an existing recovery action visible while its retry is loading.</summary>
    private bool _dashboardRecommendationRecoveryLoading;
    /// <summary>Owns loading cleanup independently of data-publication validity.</summary>
    private object? _dashboardRecommendationLoadingOwner;
    private TextBlock? _dashboardRecommendationStatus;
    private Button? _dashboardRecommendationRetry;
    private long _dashboardRecommendationFilterVersion;
    /// <summary>A recently added album for the dashboard, from the local library or a remote server.</summary>
    /// <param name="Id">Album identifier within its source library.</param>
    /// <param name="Title">Album title.</param>
    /// <param name="Artist">Display artist name.</param>
    /// <param name="ArtistId">Album-artist identifier, or <see langword="null"/>.</param>
    /// <param name="AddedAt">Unix timestamp of the most recently added track in the album.</param>
    /// <param name="Server">The owning remote server, or <see langword="null"/> for the local library.</param>
    /// <param name="ArtworkPath">Local artwork file path or authenticated remote artwork URL, or <see langword="null"/>.</param>
    /// <param name="HasArtwork">Whether artwork is available for the album.</param>
    /// <param name="IsFavorite">Whether the album is flagged as a favorite (local flag or client-side remote favorite).</param>
    /// <param name="LogicalAlbumIds">All provider-local album identifiers represented by this logical album.</param>
    /// <param name="LogicalAlbumParts">Source-aware album identities represented by this logical album.</param>
    private sealed record DashboardAlbum(
        long Id,
        string Title,
        string Artist,
        long? ArtistId,
        long AddedAt,
        OrynivoServerSettings? Server,
        string? ArtworkPath,
        bool HasArtwork,
        bool IsFavorite,
        IReadOnlyList<long>? LogicalAlbumIds = null,
        IReadOnlyList<LogicalAlbumPart>? LogicalAlbumParts = null);

    /// <summary>
    /// Loads the recently added albums for the dashboard, merging the local library with every
    /// configured remote Orynivo Server and keeping the globally most recent entries.
    /// </summary>
    /// <param name="perSource">Maximum entries to fetch per source and to return overall.</param>
    /// <returns>The merged, recency-sorted recently added albums.</returns>
    private async Task<List<DashboardAlbum>> LoadRecentAlbumsAsync(
        int perSource = 20,
        DashboardBuildMetrics? metrics = null)
    {
        var localTimer = Stopwatch.StartNew();
        var local = await Task.Run(() =>
        {
            using var db = AudioDatabase.OpenDefault();
            return db.GetRecentAlbums(perSource);
        });
        metrics?.Record("recent-albums-local", localTimer.ElapsedMilliseconds);

        var combined = local
            .Select(a => new DashboardAlbum(
                a.Id, a.Title, a.Artist, a.ArtistId, a.AddedAt,
                null, a.ArtworkPath ?? a.ThumbPath, !string.IsNullOrEmpty(a.ArtworkPath ?? a.ThumbPath),
                a.IsFavorite))
            .ToList();

        var servers = _settings.OrynivoServers ?? [];
        if (servers.Count > 0)
        {
            var remoteTimer = Stopwatch.StartNew();
            var remoteTasks = servers
                .Select(server => (Server: server, Task: _orynivoClient.GetRecentAlbumsAsync(server, perSource)))
                .ToList();
            try { await Task.WhenAll(remoteTasks.Select(t => t.Task)); }
            catch { /* Individual failures already yield empty lists. */ }

            foreach (var (server, task) in remoteTasks)
            {
                if (!task.IsCompletedSuccessfully)
                    continue;
                combined.AddRange(task.Result.Select(a => new DashboardAlbum(
                    a.Id, a.Title, a.Artist, a.ArtistId, a.AddedAt,
                    server,
                    a.HasArtwork ? OrynivoServerClient.GetAlbumArtworkUrl(server, a.Id, 320) : null,
                    a.HasArtwork,
                    IsOrynivoFavorite(server, "Album", a.Id))));
            }
            metrics?.Record("recent-albums-remote", remoteTimer.ElapsedMilliseconds);
        }

        return MergeDashboardAlbums(combined)
            .OrderByDescending(a => a.AddedAt)
            .Take(perSource)
            .ToList();
    }

    /// <summary>Rejects pending Dashboard refreshes while retaining displayed session sections.</summary>
    private void InvalidateDashboardCatalogCache() =>
        Interlocked.Increment(ref _dashboardCatalogGeneration);

    /// <summary>A ranked recommendation result with explicit source completeness.</summary>
    /// <param name="Albums">Usable albums ranked against the local listening history.</param>
    /// <param name="IsPartial">Whether one or more remote sources failed.</param>
    private sealed record DashboardRecommendationResult(List<DashboardAlbum> Albums, bool IsPartial);

    /// <summary>Ranks local and healthy remote candidates against a captured history period and mood.</summary>
    /// <param name="metrics">Optional sanitized phase measurements.</param>
    /// <returns>Ranked albums and whether any remote source failed.</returns>
    private async Task<DashboardRecommendationResult> LoadDashboardRecommendationsAsync(
        DashboardBuildMetrics? metrics = null)
    {
        var period = _dashboardRecommendationPeriod;
        var mood = _dashboardRecommendationMood;
        var servers = (_settings.OrynivoServers ?? []).Select(server => new OrynivoServerSettings
        {
            Id = server.Id,
            Name = server.Name,
            BaseUrl = server.BaseUrl,
            ApiKey = server.ApiKey,
            ProfileId = server.ProfileId,
            StreamingFormat = server.StreamingFormat,
            StreamingBitrateKbps = server.StreamingBitrateKbps
        }).ToList();
        var since = period switch
        {
            RecommendationPeriod.LastWeek => DateTimeOffset.Now.AddDays(-7).ToUnixTimeSeconds(),
            RecommendationPeriod.LastMonth => DateTimeOffset.Now.AddDays(-30).ToUnixTimeSeconds(),
            _ => (long?)null
        };

        var localTimer = Stopwatch.StartNew();
        var localProfile = await Task.Run(() =>
        {
            using var db = AudioDatabase.OpenDefault();
            return (
                Genres: db.GetTopGenres(50, since),
                Played: db.GetPlayedAlbumIdentities(since),
                Albums: db.GetRecommendationAlbums());
        });
        metrics?.Record("recommendations-local", localTimer.ElapsedMilliseconds);

        var candidates = localProfile.Albums.Select(album =>
            new DashboardRecommendationCandidate(
                new DashboardAlbum(
                    album.Id,
                    album.Title,
                    album.Artist,
                    album.ArtistId,
                    0,
                    null,
                    album.ArtworkPath,
                    !string.IsNullOrWhiteSpace(album.ArtworkPath),
                    album.IsFavorite),
                album.Genres,
                album.AverageBpm)).ToList();

        var remoteTimer = Stopwatch.StartNew();
        var remoteTasks = servers
            .Select(server => (Server: server, Task: _orynivoClient.GetRecommendationAlbumsStrictAsync(server)))
            .ToList();
        try { await Task.WhenAll(remoteTasks.Select(item => item.Task)); }
        catch (Exception)
        {
            // WhenAll observes every source failure; successful sources remain usable.
        }
        var isPartial = remoteTasks.Any(item => !item.Task.IsCompletedSuccessfully);

        foreach (var (server, task) in remoteTasks)
        {
            if (!task.IsCompletedSuccessfully)
                continue;
            candidates.AddRange(task.Result.Select(album =>
                new DashboardRecommendationCandidate(
                    new DashboardAlbum(
                        album.Id,
                        album.Title,
                        album.Artist,
                        album.ArtistId,
                        0,
                        server,
                        !string.IsNullOrWhiteSpace(album.ArtworkPath)
                            ? OrynivoServerClient.GetAlbumArtworkUrl(server, album.Id, 320)
                            : null,
                        !string.IsNullOrWhiteSpace(album.ArtworkPath),
                        IsOrynivoFavorite(server, "Album", album.Id)),
                    album.Genres,
                    album.AverageBpm)));
        }
        metrics?.Record("recommendations-remote", remoteTimer.ElapsedMilliseconds);

        candidates = MergeDashboardRecommendationCandidates(candidates);

        if (localProfile.Genres.Count == 0)
            return new DashboardRecommendationResult([], isPartial);

        var maximumGenreSeconds = Math.Max(1, localProfile.Genres.Max(item => item.Seconds));
        var genreWeights = localProfile.Genres
            .GroupBy(item => NormalizeRecommendationToken(item.Genre), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => item.Seconds) / maximumGenreSeconds,
                StringComparer.Ordinal);
        var played = localProfile.Played
            .Select(item => RecommendationAlbumKey(item.Album, item.Artist))
            .ToHashSet(StringComparer.Ordinal);

        var albums = candidates
            .Select(candidate =>
            {
                var genreScore = SplitRecommendationGenres(candidate.Genres)
                    .Select(genre => genreWeights.GetValueOrDefault(genre))
                    .DefaultIfEmpty(0)
                    .Max();
                if (genreScore <= 0)
                    return (Candidate: candidate, Score: 0d);

                var moodFactor = RecommendationMoodFactor(
                    mood,
                    candidate.Genres,
                    candidate.AverageBpm);
                var heardFactor = played.Contains(RecommendationAlbumKey(
                    candidate.Album.Title,
                    candidate.Album.Artist))
                    ? 0.35
                    : 1.0;
                var favoriteBonus = candidate.Album.IsFavorite ? 0.05 : 0;
                return (Candidate: candidate, Score: genreScore * moodFactor * heardFactor + favoriteBonus);
            })
            .Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Candidate.Album.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(item => item.Candidate.Album)
            .Take(20)
            .ToList();
        return new DashboardRecommendationResult(albums, isPartial);
    }

    private static IEnumerable<string> SplitRecommendationGenres(string? genres) =>
        (genres ?? string.Empty)
        .Split(new[] { ';', ',', '/', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(NormalizeRecommendationToken)
        .Where(value => value.Length > 0)
        .Distinct(StringComparer.Ordinal);

    private static string NormalizeRecommendationToken(string? value) =>
        ArtistNameNormalizer.CreateComparisonKey(value);

    private static string RecommendationAlbumKey(string? album, string? artist) =>
        $"{NormalizeRecommendationToken(album)}\u001f{NormalizeRecommendationToken(artist)}";

    private static List<DashboardAlbum> MergeDashboardAlbums(IEnumerable<DashboardAlbum> albums) =>
        albums
            .Where(album => IsKnownAlbumTitle(album.Title))
            .GroupBy(
                album => RecommendationAlbumKey(album.Title, album.Artist),
                StringComparer.Ordinal)
            .Select(group => MergeDashboardAlbumGroup(group.ToList()))
            .ToList();

    private static DashboardAlbum MergeDashboardAlbumGroup(IReadOnlyList<DashboardAlbum> albums)
    {
        var representative = albums
            .OrderByDescending(album => album.Server is null)
            .ThenByDescending(album => album.HasArtwork)
            .ThenByDescending(album => album.AddedAt)
            .ThenBy(album => album.Id)
            .First();
        var artworkSource = albums.FirstOrDefault(album => album.HasArtwork);
        return representative with
        {
            AddedAt = albums.Max(album => album.AddedAt),
            IsFavorite = albums.Any(album => album.IsFavorite),
            ArtworkPath = artworkSource?.ArtworkPath ?? representative.ArtworkPath,
            HasArtwork = artworkSource is not null || representative.HasArtwork,
            LogicalAlbumIds = albums
                .SelectMany(album => album.LogicalAlbumIds ?? [album.Id])
                .Distinct()
                .ToList(),
            LogicalAlbumParts = albums
                .SelectMany(album => album.LogicalAlbumParts ??
                    [new LogicalAlbumPart(album.Id, album.ArtistId, album.Server)])
                .DistinctBy(part => $"{part.Server?.Id ?? LocalSourceKey}:{part.AlbumId}")
                .ToList()
        };
    }

    private static List<DashboardRecommendationCandidate> MergeDashboardRecommendationCandidates(
        IEnumerable<DashboardRecommendationCandidate> candidates) =>
        candidates
            .Where(candidate => IsKnownAlbumTitle(candidate.Album.Title))
            .GroupBy(
                candidate => RecommendationAlbumKey(candidate.Album.Title, candidate.Album.Artist),
                StringComparer.Ordinal)
            .Select(group =>
            {
                var values = group.ToList();
                var bpms = values
                    .Select(value => value.AverageBpm)
                    .OfType<double>()
                    .Where(value => value > 0)
                    .ToList();
                return new DashboardRecommendationCandidate(
                    MergeDashboardAlbumGroup(values.Select(value => value.Album).ToList()),
                    string.Join(';', values
                        .SelectMany(value => SplitRecommendationGenres(value.Genres))
                        .Distinct(StringComparer.Ordinal)),
                    bpms.Count == 0 ? null : bpms.Average());
            })
            .ToList();

    private static double RecommendationMoodFactor(
        RecommendationMood mood,
        string? genres,
        double? averageBpm)
    {
        if (mood == RecommendationMood.All)
            return 1;

        var genreText = string.Join(' ', SplitRecommendationGenres(genres));
        var matches = mood switch
        {
            RecommendationMood.Relaxed =>
                averageBpm is > 0 and <= 105 ||
                ContainsAny(genreText, "ambient", "chill", "classical", "jazz", "acoustic", "soul"),
            RecommendationMood.Energetic =>
                averageBpm >= 120 ||
                ContainsAny(genreText, "rock", "metal", "dance", "electronic", "punk", "techno"),
            RecommendationMood.Happy =>
                ContainsAny(genreText, "pop", "disco", "funk", "reggae", "dance", "ska"),
            RecommendationMood.Melancholic =>
                ContainsAny(genreText, "blues", "ambient", "classical", "gothic", "sad", "doom"),
            _ => true
        };
        return matches ? 1.4 : 0.55;
    }

    private static bool ContainsAny(string value, params string[] tokens) =>
        tokens.Any(token => value.Contains(token, StringComparison.Ordinal));

    /// <summary>Builds recommendations or recovery controls without implying a successful empty result.</summary>
    /// <param name="albums">The last successfully resolved recommendation albums.</param>
    /// <param name="hasCompletedResult">Whether a successful result exists, including an empty result.</param>
    private void DashboardBuildRecommendations(List<DashboardAlbum> albums, bool hasCompletedResult = true)
    {
        var period = new ComboBox
        {
            Name = "RecommendationPeriodFilter",
            MinWidth = 150,
            Height = 30,
            ItemsSource = new[]
            {
                LocalizationManager.Current.PeriodLast7Days,
                LocalizationManager.Current.PeriodLast30Days,
                LocalizationManager.Current.PeriodAllTime
            },
            SelectedIndex = (int)_dashboardRecommendationPeriod
        };
        period.SelectionChanged += DashboardRecommendationPeriod_OnSelectionChanged;

        var mood = new ComboBox
        {
            Name = "RecommendationMoodFilter",
            MinWidth = 150,
            Height = 30,
            ItemsSource = new[]
            {
                LocalizationManager.Current.RecommendationMoodAll,
                LocalizationManager.Current.RecommendationMoodRelaxed,
                LocalizationManager.Current.RecommendationMoodEnergetic,
                LocalizationManager.Current.RecommendationMoodHappy,
                LocalizationManager.Current.RecommendationMoodMelancholic
            },
            SelectedIndex = (int)_dashboardRecommendationMood
        };
        mood.SelectionChanged += DashboardRecommendationMood_OnSelectionChanged;

        var listMode = new RadioButton
        {
            Name = "RecommendationListMode",
            GroupName = "DashboardRecommendationViewMode",
            Content = LocalizationManager.Current.RecommendationListView,
            Theme = FindResource<ControlTheme>("ViewModeRadioTheme"),
            MinWidth = 76,
            Padding = new Thickness(14, 7),
            IsChecked = !_settings.DashboardRecommendationStageView
        };
        var stageMode = new RadioButton
        {
            Name = "RecommendationStageMode",
            GroupName = "DashboardRecommendationViewMode",
            Content = LocalizationManager.Current.RecommendationStageView,
            Theme = FindResource<ControlTheme>("ViewModeRadioTheme"),
            MinWidth = 76,
            Padding = new Thickness(14, 7),
            IsChecked = _settings.DashboardRecommendationStageView
        };
        var modeSwitch = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            MinHeight = 44,
            Padding = new Thickness(3),
            Background = FindResource<IBrush>("AppButtonBrush"),
            BorderBrush = FindResource<IBrush>("AppButtonBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { listMode, stageMode }
            }
        };
        var filters = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            ItemSpacing = 8,
            LineSpacing = 8,
            Children =
            {
                LabelRecommendationFilter(period, LocalizationManager.Current.RecommendationPeriodLabel),
                LabelRecommendationFilter(mood, LocalizationManager.Current.RecommendationMoodLabel),
                modeSwitch
            }
        };
        modeSwitch.SizeChanged += (_, _) =>
        {
            // Compare the input boxes with the switch itself, rather than with
            // their label-and-input groups, including larger localized text.
            foreach (var group in filters.Children.OfType<StackPanel>())
                if (group.Children.LastOrDefault() is Border inputRow)
                    inputRow.MinHeight = Math.Max(44, modeSwitch.Bounds.Height);
        };

        var contentHost = new Border { Name = "RecommendationContent" };
        var loadingStatus = new TextBlock
        {
            Name = "RecommendationLoadingStatus",
            Text = LocalizationManager.Current.RecommendationLoading,
            Foreground = FindResource<IBrush>("AppSecondaryTextBrush"),
            FontSize = ResolveFontSize("FontSizeMeta"),
            TextWrapping = TextWrapping.Wrap,
            IsVisible = _dashboardRecommendationFilterLoading
        };
        AutomationProperties.SetLiveSetting(loadingStatus, AutomationLiveSetting.Polite);
        var retry = new Button
        {
            Name = "RecommendationRetry",
            Content = LocalizationManager.Current.LibraryLoadRetry,
            IsVisible = _dashboardRecommendationRefreshFailed,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        retry.Click += async (_, _) =>
        {
            if (retry.IsKeyboardFocusWithin)
                period.Focus(NavigationMethod.Tab);
            await RefreshRecommendationFiltersAsync();
        };
        _dashboardRecommendationStatus = loadingStatus;
        _dashboardRecommendationRetry = retry;
        SetRecommendationFilterLoading(_dashboardRecommendationFilterLoading);
        void ApplyViewMode()
        {
            contentHost.Child = !hasCompletedResult ? null : albums.Count == 0
                ? DashboardNoDataText(LocalizationManager.Current.RecommendationNoMatches)
                : _settings.DashboardRecommendationStageView
                    ? DashboardCreateRecommendationStage(albums)
                    : DashboardCreateRecentAlbumsStrip(albums);
        }

        listMode.IsCheckedChanged += (_, _) =>
        {
            if (listMode.IsChecked != true || !_settings.DashboardRecommendationStageView)
                return;
            _settings.DashboardRecommendationStageView = false;
            ApplyViewMode();
            _ = Task.Run(() => _settingsStore.Save(_settings));
        };
        stageMode.IsCheckedChanged += (_, _) =>
        {
            if (stageMode.IsChecked != true || _settings.DashboardRecommendationStageView)
                return;
            _settings.DashboardRecommendationStageView = true;
            ApplyViewMode();
            _ = Task.Run(() => _settingsStore.Save(_settings));
        };
        ApplyViewMode();
        DashboardPanel.Children.Add(DashboardBuildMediaSectionCard(
            LocalizationManager.Current.AlbumRecommendations,
            null,
            new StackPanel { Spacing = 6, Children = { loadingStatus, retry, contentHost } },
            null,
            filters));
    }

    /// <summary>Groups a recommendation selector with its wrapping visible and accessible label.</summary>
    /// <param name="selector">The filter selector.</param>
    /// <param name="text">The localized filter label.</param>
    /// <returns>The label and selector as a single wrapping item.</returns>
    private StackPanel LabelRecommendationFilter(ComboBox selector, string text)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = ResolveFontSize("FontSizeCaption"),
            Foreground = FindResource<IBrush>("AppSecondaryTextBrush"),
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetLabeledBy(selector, label);
        AutomationProperties.SetName(selector, text);
        selector.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel
        {
            Spacing = 4,
            Children =
            {
                label,
                new Border { MinHeight = 44, Child = selector }
            }
        };
    }

    /// <summary>Builds the tall cover-flow stage used by Dashboard album recommendations.</summary>
    /// <param name="albums">Ranked recommendation albums.</param>
    /// <returns>A stage with circular previous/next navigation.</returns>
    private Control DashboardCreateRecommendationStage(IReadOnlyList<DashboardAlbum> albums)
    {
        _dashboardRecommendationStageIndex = Math.Clamp(
            _dashboardRecommendationStageIndex,
            0,
            Math.Max(0, albums.Count - 1));
        var stage = new Grid
        {
            ClipToBounds = true,
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto)
            }
        };
        var title = LocalizationManager.Current.AlbumRecommendations;
        var previous = DashboardCreateCarouselButton(forward: false, title);
        var next = DashboardCreateCarouselButton(forward: true, title);
        previous.Name = "RecommendationStagePrevious";
        next.Name = "RecommendationStageNext";
        previous.Width = next.Width = 32;
        previous.Height = next.Height = 32;
        previous.IsEnabled = next.IsEnabled = albums.Count > 1;
        var navigation = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 8,
            Margin = new Thickness(0, 2, 0, 8),
            Children = { previous, next }
        };
        stage.Children.Add(navigation);

        var viewport = new Grid { ClipToBounds = true };
        Grid.SetRow(viewport, 1);
        stage.Children.Add(viewport);
        var moving = false;
        var transitionVersion = 0;
        var viewportWidth = 0d;
        Grid? incomingDeck = null;
        Grid? deck = null;
        deck = DashboardBuildRecommendationStageDeck(
            albums,
            _dashboardRecommendationStageIndex,
            direction => _ = MoveAsync(direction));
        viewport.Children.Add(deck);

        void CompleteMove(Grid newDeck)
        {
            viewport.Children.Clear();
            viewport.Children.Add(newDeck);
            newDeck.Opacity = 1;
            newDeck.RenderTransform = null;
            newDeck.IsEnabled = true;
            deck = newDeck;
            incomingDeck = null;
            moving = false;
        }

        viewport.SizeChanged += (_, _) =>
        {
            if (Math.Abs(viewport.Bounds.Width - viewportWidth) < 0.5)
                return;
            viewportWidth = viewport.Bounds.Width;
            if (incomingDeck is { } pending)
            {
                // Settle the admitted album before both frames reflow. The
                // old animation must never remove or disable a resized frame.
                transitionVersion++;
                CompleteMove(pending);
            }
        };
        viewport.DetachedFromVisualTree += (_, _) =>
        {
            transitionVersion++;
            if (incomingDeck is { } pending)
                CompleteMove(pending);
        };

        async Task MoveAsync(int direction)
        {
            if (moving || albums.Count < 2)
                return;
            moving = true;
            var version = ++transitionVersion;
            var oldDeck = deck!;
            _dashboardRecommendationStageIndex =
                (_dashboardRecommendationStageIndex + direction + albums.Count) % albums.Count;
            var newDeck = DashboardBuildRecommendationStageDeck(
                albums,
                _dashboardRecommendationStageIndex,
                nextDirection => _ = MoveAsync(nextDirection));
            if (!MotionPreferences.ShouldAnimate(_settings.ReduceMotion))
            {
                CompleteMove(newDeck);
                return;
            }

            incomingDeck = newDeck;
            oldDeck.IsEnabled = false;
            newDeck.IsEnabled = false;
            newDeck.Opacity = 0;
            var oldMotion = new TransformGroup();
            var oldRotate = new RotateTransform();
            var oldTranslate = new TranslateTransform();
            oldMotion.Children.Add(oldRotate);
            oldMotion.Children.Add(oldTranslate);
            oldDeck.RenderTransform = oldMotion;
            oldDeck.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            var newMotion = new TransformGroup();
            var newRotate = new RotateTransform { Angle = direction * 2.5 };
            const double travel = 24;
            var newTranslate = new TranslateTransform { X = direction * travel };
            newMotion.Children.Add(newRotate);
            newMotion.Children.Add(newTranslate);
            newDeck.RenderTransform = newMotion;
            newDeck.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            viewport.Children.Add(newDeck);

            const int frameCount = 15;
            for (var frame = 1; frame <= frameCount; frame++)
            {
                if (version != transitionVersion)
                    return;
                var progress = frame / (double)frameCount;
                var eased = 1 - Math.Pow(1 - progress, 3);
                oldDeck.Opacity = 1 - eased;
                oldTranslate.X = -direction * travel * eased;
                oldRotate.Angle = -direction * 2.5 * eased;
                newDeck.Opacity = eased;
                newTranslate.X = direction * travel * (1 - eased);
                newRotate.Angle = direction * 2.5 * (1 - eased);
                await Task.Delay(16);
            }

            if (version == transitionVersion)
                CompleteMove(newDeck);
        }

        previous.Click += (_, e) =>
        {
            e.Handled = true;
            _ = MoveAsync(-1);
        };
        next.Click += (_, e) =>
        {
            e.Handled = true;
            _ = MoveAsync(1);
        };
        return stage;
    }

    /// <summary>Builds a measured recommendation frame with up to four pairs of side previews.</summary>
    /// <param name="albums">Ranked recommendation albums.</param>
    /// <param name="centerIndex">Index shown in the center.</param>
    /// <param name="move">Callback receiving minus one or plus one when a side album is selected.</param>
    /// <returns>The arranged cover deck.</returns>
    private Grid DashboardBuildRecommendationStageDeck(
        IReadOnlyList<DashboardAlbum> albums,
        int centerIndex,
        Action<int> move)
    {
        var deck = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        var template = FindResource<IDataTemplate>("AlbumArtworkCardTemplate");
        if (template is null)
            return deck;

        // Build each bound card only once. Width changes rearrange these controls
        // without reading the catalog, replacing the active album, or reloading art.
        var cards = new List<(int Offset, Control Card, Border Host, ScaleTransform Scale)>();
        var usedIndices = new HashSet<int>();
        foreach (var offset in new[] { 0, -1, 1, -2, 2, -3, 3, -4, 4 })
        {
            if (albums.Count == 0)
                break;
            var albumIndex = ((centerIndex + offset) % albums.Count + albums.Count) % albums.Count;
            if (!usedIndices.Add(albumIndex))
                continue;

            var isCenter = offset == 0;
            var distance = Math.Abs(offset);
            var card = BuildRecentAlbumCard(albums[albumIndex], template);
            card.Margin = new Thickness(0);
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;
            card.IsHitTestVisible = isCenter;
            if (!isCenter)
                KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.None);
            var scale = new ScaleTransform();
            var transforms = new TransformGroup();
            transforms.Children.Add(scale);
            transforms.Children.Add(new SkewTransform
            {
                AngleY = offset < 0 ? -7 : offset > 0 ? 7 : 0
            });
            transforms.Children.Add(new RotateTransform
            {
                Angle = offset < 0 ? 3.5 : offset > 0 ? -3.5 : 0
            });
            card.RenderTransform = transforms;
            card.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);

            var host = new Border
            {
                Opacity = distance switch { 0 => 1, 1 => 0.84, 2 => 0.69, 3 => 0.54, _ => 0.42 },
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(isCenter ? StandardCursorType.Arrow : StandardCursorType.Hand),
                Child = card,
                ZIndex = 10 - distance,
                RenderTransform = new TranslateTransform()
            };
            if (!isCenter)
            {
                var direction = Math.Sign(offset);
                host.PointerPressed += (_, e) =>
                {
                    if (e.GetCurrentPoint(host).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
                        return;
                    e.Handled = true;
                    move(direction);
                };
            }
            deck.Children.Add(host);
            cards.Add((offset, card, host, scale));
        }

        var previousWidth = double.NaN;
        var arranging = false;
        void ArrangeCards()
        {
            if (arranging || cards.Count == 0)
                return;
            arranging = true;
            try
            {
                var width = deck.Bounds.Width > 0 ? deck.Bounds.Width : 340;
                var cardWidth = 180d;
                var cardHeight = 276d;
                foreach (var (_, card, _, _) in cards)
                {
                    card.Measure(new Size(cardWidth, double.PositiveInfinity));
                    cardHeight = Math.Max(cardHeight, card.DesiredSize.Height);
                }

                // Include the complete template root, rather than a stretched
                // host's guessed height. The same transform drives rendering
                // and the footprint calculation, including skew and rotation.
                (double Width, double Height) Footprint(int distance, double growth)
                {
                    var item = cards.First(entry => Math.Abs(entry.Offset) == distance);
                    var baseScale = distance switch
                    {
                        0 => 1.18, 1 => 0.95, 2 => 0.88, 3 => 0.81, _ => 0.74
                    };
                    item.Scale.ScaleX = baseScale * growth * (distance == 0 ? 1 : 0.9);
                    item.Scale.ScaleY = baseScale * growth;
                    var matrix = item.Card.RenderTransform!.Value;
                    var points = new[]
                    {
                        new Point(-cardWidth / 2, -cardHeight / 2),
                        new Point(cardWidth / 2, -cardHeight / 2),
                        new Point(-cardWidth / 2, cardHeight / 2),
                        new Point(cardWidth / 2, cardHeight / 2)
                    }.Select(matrix.Transform).ToArray();
                    return (points.Max(point => point.X) - points.Min(point => point.X),
                        points.Max(point => point.Y) - points.Min(point => point.Y));
                }

                var maxDistance = cards.Max(entry => Math.Abs(entry.Offset));
                const double overlap = 18;
                const double edgeReserve = 4;
                const double travel = 24;
                var turn = Math.Sin(2.5 * Math.PI / 180);
                (double Width, double Height, double[] Centers) Geometry(int pairs, double growth)
                {
                    var center = Footprint(0, growth);
                    var span = center.Width;
                    var height = center.Height;
                    var centers = new double[pairs + 1];
                    var previous = center.Width;
                    for (var distance = 1; distance <= pairs; distance++)
                    {
                        var footprint = Footprint(distance, growth);
                        centers[distance] = centers[distance - 1] +
                            (previous + footprint.Width) / 2 - overlap * growth;
                        span = 2 * centers[distance] + footprint.Width;
                        height = Math.Max(height, footprint.Height);
                        previous = footprint.Width;
                    }
                    // Both outgoing and incoming decks turn around the frame
                    // center. Reserve their corner sweep and horizontal travel.
                    return (span + height * turn + 2 * (travel + edgeReserve),
                        height + span * turn + 2 * edgeReserve, centers);
                }

                var pairs = 0;
                for (var candidate = 1; candidate <= maxDistance; candidate++)
                {
                    if (Geometry(candidate, 1).Width > width)
                        break;
                    pairs = candidate;
                }
                var baseline = Geometry(pairs, 1);
                var growth = Math.Clamp((width - 2 * (travel + edgeReserve)) /
                    (baseline.Width - 2 * (travel + edgeReserve)), 0.5, 1.5);
                var geometry = Geometry(pairs, growth);
                deck.Height = Math.Ceiling(geometry.Height);
                foreach (var (offset, card, host, scale) in cards)
                {
                    var distance = Math.Abs(offset);
                    host.IsVisible = distance <= pairs;
                    if (!host.IsVisible)
                        continue;
                    var baseScale = distance switch
                    {
                        0 => 1.18, 1 => 0.95, 2 => 0.88, 3 => 0.81, _ => 0.74
                    };
                    scale.ScaleX = baseScale * growth * (distance == 0 ? 1 : 0.9);
                    scale.ScaleY = baseScale * growth;
                    host.Width = cardWidth;
                    host.Height = cardHeight;
                    ((TranslateTransform)host.RenderTransform!).X =
                        Math.Sign(offset) * geometry.Centers[distance];
                }
                previousWidth = width;
            }
            finally
            {
                arranging = false;
            }
        }

        deck.SizeChanged += (_, _) =>
        {
            if (Math.Abs(deck.Bounds.Width - previousWidth) >= 0.5)
                ArrangeCards();
        };
        deck.Loaded += (_, _) => ArrangeCards();
        ArrangeCards();
        return deck;
    }

    private async void DashboardRecommendationPeriod_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { SelectedIndex: >= 0 } box ||
            (RecommendationPeriod)box.SelectedIndex == _dashboardRecommendationPeriod)
        {
            return;
        }
        _dashboardRecommendationPeriod = (RecommendationPeriod)box.SelectedIndex;
        await RefreshRecommendationFiltersAsync();
    }

    private async void DashboardRecommendationMood_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { SelectedIndex: >= 0 } box ||
            (RecommendationMood)box.SelectedIndex == _dashboardRecommendationMood)
        {
            return;
        }
        _dashboardRecommendationMood = (RecommendationMood)box.SelectedIndex;
        await RefreshRecommendationFiltersAsync();
    }

    /// <summary>Refreshes only recommendations while retaining cards and ownership of other Dashboard sections.</summary>
    /// <returns>The latest recommendation-only refresh operation.</returns>
    private async Task RefreshRecommendationFiltersAsync()
    {
        if (_currentTopLevelTag != "Dashboard" || !DashboardScrollViewer.IsVisible ||
            !HasConfiguredLibrarySources)
            return;
        var version = ++_dashboardRecommendationFilterVersion;
        var buildVersion = _dashboardBuildVersion;
        var generation = Volatile.Read(ref _dashboardCatalogGeneration);
        var rootRequest = _topLevelViewLoads.CaptureCurrent();
        var restoreContext = _navigationRestores.Context;
        var period = _dashboardRecommendationPeriod;
        var mood = _dashboardRecommendationMood;
        var previewVersion = Volatile.Read(ref _previewConfigurationVersion);
        var previewIdentity = ViewPreviewIdentity();
        var recommendationKey = $"dashboard-recommendations;{period};{mood}";
        bool CanPublish() => version == _dashboardRecommendationFilterVersion &&
            buildVersion == _dashboardBuildVersion &&
            generation == Volatile.Read(ref _dashboardCatalogGeneration) &&
            period == _dashboardRecommendationPeriod && mood == _dashboardRecommendationMood &&
            _topLevelViewLoads.IsCurrent(rootRequest) &&
            (restoreContext is null || _navigationRestores.IsCurrent(restoreContext)) &&
            _currentTopLevelTag == "Dashboard" && DashboardScrollViewer.IsVisible;
        var task = ShareDashboardRefreshAsync("recommendations", () => LoadDashboardRecommendationsAsync());
        try
        {
            await PublishDashboardRecommendationsAsync(task, period, mood, CanPublish,
                previewIdentity, recommendationKey, previewVersion);
        }
        catch (Exception) { /* The publication helper already exposes localized recovery controls. */ }
    }

    /// <summary>Publishes a current recommendation outcome and persists only complete successful results.</summary>
    /// <param name="task">Observed source work, potentially shared with another refresh.</param>
    /// <param name="period">Captured listening-history window.</param>
    /// <param name="mood">Captured ranking preference.</param>
    /// <param name="canPublish">Enclosing build, filter, catalog, and navigation ownership guard.</param>
    /// <param name="previewIdentity">Captured source/profile preview identity.</param>
    /// <param name="recommendationKey">Captured filter-specific preview key.</param>
    /// <param name="previewVersion">Captured preview configuration generation.</param>
    /// <returns>A task completing after the source outcome has been observed.</returns>
    private async Task PublishDashboardRecommendationsAsync(
        Task<DashboardRecommendationResult> task,
        RecommendationPeriod period,
        RecommendationMood mood,
        Func<bool> canPublish,
        string previewIdentity,
        string recommendationKey,
        int previewVersion)
    {
        var loadingOwner = new object();
        if (canPublish())
        {
            _dashboardRecommendationLoadingOwner = loadingOwner;
            _dashboardRecommendationRecoveryLoading = _dashboardRecommendationRefreshFailed ||
                _dashboardRecommendationRefreshPartial ||
                (_dashboardRecommendationFilterLoading && _dashboardRecommendationRecoveryLoading);
            _dashboardRecommendationRefreshFailed = false;
            _dashboardRecommendationRefreshPartial = false;
            SetRecommendationFilterLoading(true);
        }
        try
        {
            var result = await task;
            if (!canPublish()) return;
            if (result.IsPartial && result.Albums.Count == 0)
            {
                PublishFailure();
                return;
            }
            var albums = result.Albums;
            _dashboardRecommendationRefreshFailed = false;
            _dashboardRecommendationRefreshPartial = result.IsPartial;
            PublishDashboardSection(DashboardRecommendationsSection, new
            {
                Albums = DashboardAlbumDisplayInputs(albums),
                Period = period,
                Mood = mood,
                result.IsPartial,
                _settings.DashboardRecommendationStageView
            }, () => DashboardBuildRecommendations(albums));
            if (!result.IsPartial)
                SaveViewPreview(previewIdentity, recommendationKey, SavePreviewAlbums(albums), previewVersion);
        }
        catch (Exception)
        {
            if (canPublish()) PublishFailure();
            throw;
        }
        finally
        {
            if (ReferenceEquals(_dashboardRecommendationLoadingOwner, loadingOwner))
            {
                _dashboardRecommendationLoadingOwner = null;
                if (!canPublish())
                {
                    // Catalog/navigation invalidation rejects data, but the same loading
                    // owner must still release its retained controls for a fresh retry.
                    _dashboardRecommendationRefreshFailed = true;
                    _dashboardRecommendationRefreshPartial = false;
                }
                SetRecommendationFilterLoading(false);
            }
        }

        void PublishFailure()
        {
            _dashboardRecommendationRefreshFailed = true;
            _dashboardRecommendationRefreshPartial = false;
            if (_dashboardSections[DashboardRecommendationsSection].Content is null)
                PublishDashboardSection(DashboardRecommendationsSection,
                    new { RecommendationRefreshFailed = true },
                    () => DashboardBuildRecommendations([], hasCompletedResult: false));
        }
    }

    /// <summary>Updates loading, partial-source, and failure recovery notices without replacing cards.</summary>
    /// <param name="loading">Whether a filter refresh is pending.</param>
    private void SetRecommendationFilterLoading(bool loading)
    {
        _dashboardRecommendationFilterLoading = loading;
        if (!loading)
            _dashboardRecommendationRecoveryLoading = false;
        if (_dashboardRecommendationStatus is { } status)
        {
            status.Text = loading ? LocalizationManager.Current.RecommendationLoading
                : _dashboardRecommendationRefreshFailed ? LocalizationManager.Current.RecommendationRefreshFailed
                : _dashboardRecommendationRefreshPartial ? LocalizationManager.Current.RecommendationRefreshPartial
                : LocalizationManager.Current.RecommendationLoading;
            status.IsVisible = loading || _dashboardRecommendationRefreshFailed || _dashboardRecommendationRefreshPartial;
            if (_dashboardRecommendationRetry is { } retry)
            {
                retry.IsVisible = _dashboardRecommendationRefreshFailed || _dashboardRecommendationRefreshPartial ||
                    (loading && _dashboardRecommendationRecoveryLoading);
                retry.IsEnabled = !loading;
            }
        }
    }
}
