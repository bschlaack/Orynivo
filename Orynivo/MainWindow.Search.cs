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
/// Local and remote library search, result scoring, and the shared three-section
/// search result grids for <see cref="MainWindow"/>.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Abandons the previous query immediately before starting the existing debounce timer.</summary>
    /// <param name="sender">Search text box.</param>
    /// <param name="e">Text change event.</param>
    private void SearchTextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_navigationRestores.TryAdmitNavigation()) return;
        UpdateSearchScopePresentation();
        CancelLibrarySearch();
        UpdateSaveSmartPlaylistButtonState();
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private CancellationTokenSource? _librarySearchCts;
    private int _librarySearchVersion;
    private int? _librarySearchRetryVersion;
    private LibraryLoadResult<ContentRow>? _librarySearchLoadResult;
    private string? _librarySearchQuery;
    private OrynivoServerSettings? _librarySearchOnlyServer;
    private TrackFacetFilterSnapshot? _librarySearchFilters;

    /// <summary>Searches selected local and remote sources through the shared cancellable search owner.</summary>
    /// <param name="query">Original search text.</param>
    /// <returns>A task completing after publication or abandonment.</returns>
    private Task ShowSearchResultsAsync(string query) => ShowLibrarySearchResultsAsync(query);

    /// <summary>Cancels pending searches, stored-playlist publication, and debounce work before changing navigation or source context.</summary>
    /// <param name="clearResult">Whether navigation also clears the published result and retry context.</param>
    /// <param name="cancelPlaylist">Whether the caller also owns abandonment of the current playlist load.</param>
    private void CancelLibrarySearch(bool clearResult = true, bool cancelPlaylist = true)
    {
        if (cancelPlaylist)
            CancelPlaylistLoad();
        if (clearResult)
            _searchTimer?.Stop();
        CancelAndDispose(ref _librarySearchCts);
        ++_librarySearchVersion;
        _librarySearchRetryVersion = null;
        if (clearResult)
        {
            _librarySearchLoadResult = null;
            _librarySearchQuery = null;
            _librarySearchOnlyServer = null;
            _librarySearchFilters = null;
        }
        UpdateUnifiedLibraryLoadNotice();
    }

    /// <summary>Loads one captured search context, retaining successful sources and rejecting stale publication.</summary>
    /// <param name="query">Original search text.</param>
    /// <param name="onlyServer">Optional server-scoped search context.</param>
    /// <param name="isRetry">Whether usable rows and view position should be retained.</param>
    /// <returns>A task completing after publication or abandonment.</returns>
    private async Task ShowLibrarySearchResultsAsync(string query, OrynivoServerSettings? onlyServer = null, bool isRetry = false)
    {
        if (!_navigationRestores.TryAdmitNavigation()) return;
        if (string.IsNullOrWhiteSpace(query))
        {
            CancelLibrarySearch();
            if (onlyServer is not null)
                await LoadOrynivoViewAsync();
            else if (NavListBox.SelectedItem is ListBoxItem { Tag: string tag })
                await ShowTopLevelViewAsync(tag);
            return;
        }

        var previousResult = isRetry ? _librarySearchLoadResult : null;
        var filters = (isRetry ? _librarySearchFilters : null)
            ?? new TrackFacetFilterSnapshot(_trackFavoritesOnly, _selectedTrackGenres,
                _selectedTrackFormats, _selectedTrackBitrates, _selectedTrackSources);
        if (!SearchResultsScrollViewer.IsVisible)
            PushCurrentNavigationState();
        ResetDrilldownState(clearNavigationHistory: false);
        _librarySearchCts = new CancellationTokenSource();
        var token = _librarySearchCts.Token;
        var version = ++_librarySearchVersion;
        var generation = _unifiedLibraryLoads.Generation;
        _librarySearchQuery = query;
        _librarySearchOnlyServer = onlyServer;
        _librarySearchLoadResult = previousResult;
        _librarySearchRetryVersion = isRetry ? version : null;
        _librarySearchFilters = filters;
        var favorites = new HashSet<string>(ActiveUserProfile.OrynivoServerFavorites, StringComparer.Ordinal);
        var configuredServers = onlyServer is null ? (_settings.OrynivoServers ?? []).ToArray() : new[] { onlyServer };
        var servers = configuredServers
            .Where(server => filters.IncludesSource(GetServerSourceKey(server.Id)))
            .Select(server => new OrynivoServerSettings
            {
                Id = server.Id, Name = server.Name, BaseUrl = server.BaseUrl, ApiKey = server.ApiKey,
                ProfileId = server.ProfileId, StreamingFormat = server.StreamingFormat,
                StreamingBitrateKbps = server.StreamingBitrateKbps
            }).ToArray();
        LyricsView.IsVisible = false;
        ArtistInfoView.IsVisible = false;
        PodcastInfoView.IsVisible = false;
        UpdateEntityFavoritesFilterToggle(null);
        UpdateAlphabetIndex(null, false);
        UpdateLibraryIntroCard(null);
        ContentTitleTextBlock.Text = LocalizationManager.Current.Search;
        AlbumViewModeBorder.IsVisible = false;
        TrackFilterButton.IsVisible = false;
        if (onlyServer is not null)
            SaveSmartPlaylistButton.IsVisible = false;
        ContentDataGrid.IsVisible = false;
        FolderTreeView.IsVisible = false;
        AlbumArtworkListBox.IsVisible = false;
        ArtistArtworkListBox.IsVisible = false;
        if (!isRetry)
        {
            SearchTracksSection.IsVisible = false;
            SearchAlbumsSection.IsVisible = false;
            SearchArtistsSection.IsVisible = false;
            SearchEmptyTextBlock.IsVisible = false;
        }
        SearchResultsScrollViewer.IsVisible = true;
        DashboardScrollViewer.IsVisible = false;
        UpdateSearchScopePresentation();
        InternetRadioView.IsVisible = false;
        PodcastView.IsVisible = false;
        HideAlbumDetailHeader();

        UpdateUnifiedLibraryLoadNotice();
        bool IsCurrent() => !token.IsCancellationRequested && version == _librarySearchVersion &&
                            generation == _unifiedLibraryLoads.Generation && SearchResultsScrollViewer.IsVisible;
        try
        {
            var localTask = onlyServer is null && filters.IncludesSource(LocalSourceKey)
                ? LibrarySourceLoader.LoadAsync<LibrarySearchRows>(LocalSourceKey,
                    async cancellation => new[] { await Task.Run(() => LoadLocalSearchRows(query, filters, cancellation), cancellation) }, token)
                : Task.FromResult(new LibraryLoadResult<LibrarySearchRows>([], []));
            var remoteTask = LibrarySourceBatchLoader.LoadAsync<OrynivoServerSettings, LibrarySearchRows>(servers,
                server => GetServerSourceKey(server.Id), async (server, cancellation) =>
                {
                    var provider = new OrynivoServerLibraryCatalogProvider(server, _orynivoClient,
                        (kind, id) => favorites.Contains(GetOrynivoFavoriteKey(server.Id, kind, id)), requireComplete: true);
                    var (tracks, albums, artists) = await provider.SearchFullAsync(query.Trim(), 50, cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    return new[] { new LibrarySearchRows(
                        tracks.Where(track => filters.Matches(new TrackFacetInfo(track.Id, track.IsFavorite,
                            track.Genre, track.Format, track.Bitrate, GetServerSourceKey(server.Id), track.AlbumId)))
                            .Select(track => ToCatalogTrackContentRow(track, server, registerRemoteMetadata: false)).ToList(),
                        albums.Select(album => ToCatalogAlbumContentRow(album, server)).ToList(),
                        artists.Select(artist => ToCatalogArtistContentRow(artist, server)).ToList()) };
                }, token, timeout: TimeSpan.FromSeconds(20));
            await Task.WhenAll(localTask, remoteTask);
            var result = LibraryLoadResult<LibrarySearchRows>.Combine([await localTask, await remoteTask]);
            if (!IsCurrent() || result.Status == LibraryLoadStatus.Cancelled)
                return;

            var trackRows = result.Rows.SelectMany(rows => rows.Tracks).ToList();
            var albumRows = MergeLogicalAlbumRows(result.Rows.SelectMany(rows => rows.Albums));
            var artistRows = onlyServer is null
                ? MergeUnifiedArtistRows(result.Rows.SelectMany(rows => rows.Artists))
                : result.Rows.SelectMany(rows => rows.Artists).ToList();
            var selectedRow = isRetry ? GetSelectedContentRow() : null;
            var verticalOffset = isRetry ? CaptureCurrentVerticalOffset() : null;
            _librarySearchLoadResult = new LibraryLoadResult<ContentRow>(
                [.. trackRows, .. albumRows, .. artistRows], result.Sources);
            foreach (var row in trackRows)
                if (row.OrynivoServer is not null && row.FilePath is { } path)
                    _orynivoTracksByUrl[path] = row;
            ApplySearchColumns();
            SearchTracksDataGrid.ItemsSource = trackRows;
            SearchAlbumsDataGrid.ItemsSource = albumRows;
            SearchArtistsDataGrid.ItemsSource = artistRows;
            RefreshLibrarySearchPresentation();
            if (isRetry)
                RestoreSearchSelection(selectedRow?.Id, selectedRow?.SourceKey, verticalOffset, IsCurrent, selectedRow?.EntityType);
        }
        finally
        {
            if (version == _librarySearchVersion)
            {
                _librarySearchRetryVersion = null;
                UpdateUnifiedLibraryLoadNotice();
            }
        }
    }

    /// <summary>Loads local Lucene results without accessing mutable filter selections.</summary>
    /// <param name="query">Original query preserving Lucene semantics.</param>
    /// <param name="filters">Captured facet selections.</param>
    /// <param name="token">Owning search cancellation.</param>
    /// <returns>Score-ordered local category rows.</returns>
    private LibrarySearchRows LoadLocalSearchRows(string query, TrackFacetFilterSnapshot filters, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var ids = TrackSearchIndex.SearchByCategory(query);
        token.ThrowIfCancellationRequested();
        using var db = AudioDatabase.OpenDefault();

        var trackIds = ids.Tracks.Ids;
        IReadOnlyDictionary<long, float> trackScores = ids.Tracks.Scores;
        if (filters.HasTrackFilters)
        {
            trackIds = [];
            var filteredScores = new Dictionary<long, float>();
            foreach (var batch in TrackSearchIndex.SearchTrackBatches(query, cancellationToken: token))
            {
                token.ThrowIfCancellationRequested();
                var allowed = db.GetTrackFacetsByIds(batch.Ids)
                    .Where(filters.Matches)
                    .Select(facet => facet.Id)
                    .ToHashSet();
                foreach (var id in batch.Ids)
                {
                    if (!allowed.Contains(id))
                        continue;
                    trackIds.Add(id);
                    filteredScores[id] = batch.Scores[id];
                    if (trackIds.Count == 500)
                        break;
                }
                if (trackIds.Count == 500)
                    break;
            }
            trackScores = filteredScores;
        }

        var albumScores = BuildEntityScores(db.GetAlbumIdsByTrackIds(ids.Albums.Ids), ids.Albums.Scores);
        var artistScores = MergeSearchScores(
            BuildEntityScores(db.GetArtistIdsByTrackIds(ids.Artists.Ids), ids.Artists.Scores),
            BuildEntityScores(db.GetAlbumArtistIdsByTrackIds(ids.AlbumArtists.Ids), ids.AlbumArtists.Scores));
        return new LibrarySearchRows(
            Tracks: SortBySearchScore(
                db.GetTrackListByIds(trackIds).Select(ToTrackContentRow),
                trackScores),
            Albums: SortBySearchScore(
                db.GetAlbumsByTrackIds(ids.Albums.Ids).Select(ToAlbumContentRow),
                albumScores),
            Artists: SortBySearchScore(
                db.GetArtistsByIds(artistScores.Keys).Select(ToArtistContentRow),
                artistScores));
    }

    /// <summary>Refreshes search counts, empty sections, and failure text after publication or language changes.</summary>
    private void RefreshLibrarySearchPresentation()
    {
        UpdateSearchScopePresentation();
        if (!SearchResultsScrollViewer.IsVisible || _librarySearchLoadResult is null)
            return;
        var query = _librarySearchQuery ?? string.Empty;
        var tracks = (SearchTracksDataGrid.ItemsSource as IReadOnlyCollection<ContentRow>)?.Count ?? 0;
        var albums = (SearchAlbumsDataGrid.ItemsSource as IReadOnlyCollection<ContentRow>)?.Count ?? 0;
        var artists = (SearchArtistsDataGrid.ItemsSource as IReadOnlyCollection<ContentRow>)?.Count ?? 0;
        SearchTracksSection.IsVisible = tracks > 0;
        SearchAlbumsSection.IsVisible = albums > 0;
        SearchArtistsSection.IsVisible = artists > 0;
        SearchEmptyTextBlock.IsVisible = tracks == 0 && albums == 0 && artists == 0 &&
            _librarySearchLoadResult.Status == LibraryLoadStatus.Complete;
        SearchEmptyTextBlock.Text = string.Format(LocalizationManager.Current.LibrarySearchNoMatches, query);
        ContentTitleTextBlock.Text = LocalizationManager.Current.Search;
        ContentCountTextBlock.Text = string.Format(LocalizationManager.Current.SearchResultSummary, tracks, albums, artists);
        UpdateUnifiedLibraryLoadNotice();
    }

    /// <summary>Shows a narrowed search destination beside the field and above its results.</summary>
    private void UpdateSearchScopePresentation()
    {
        var configuredServers = _settings.OrynivoServers ?? [];
        var showingSearch = SearchResultsScrollViewer.IsVisible && _librarySearchQuery is not null;
        OrynivoServerSettings? scopedServer = showingSearch ? _librarySearchOnlyServer : null;
        if (!showingSearch && _currentTopLevelTag is { } tag &&
            TryParseOrynivoServerTag(tag, out var serverId, out var view) && view == "Tracks")
        {
            scopedServer = configuredServers
                .FirstOrDefault(server => string.Equals(server.Id, serverId, StringComparison.Ordinal));
        }

        var hasSelectedSourceFilter = showingSearch
            ? _librarySearchFilters?.HasSourceFilter == true
            : _selectedTrackSources.Count > 0;
        var sourceKey = showingSearch
            ? _librarySearchFilters?.SingleSourceKey
            : _selectedTrackSources.Count == 1 ? _selectedTrackSources.First() : null;
        if (scopedServer is null && sourceKey is not null)
        {
            scopedServer = configuredServers.FirstOrDefault(server =>
                string.Equals(GetServerSourceKey(server.Id), sourceKey, StringComparison.OrdinalIgnoreCase));
        }

        var scopeText = GetSearchScopeText(scopedServer, hasSelectedSourceFilter);
        var showScope = scopedServer is not null || hasSelectedSourceFilter;
        SearchScopeTextBlock.Text = scopeText;
        SearchScopeTextBlock.IsVisible = showScope;
        SearchResultsScopeTextBlock.Text = scopeText;
        SearchResultsScopeTextBlock.IsVisible = showScope;
    }

    /// <summary>Formats a localized search scope for the selected destination and source facet.</summary>
    /// <param name="server">Optional single Orynivo Server destination.</param>
    /// <param name="hasSelectedSourceFilter">Whether selected sources narrow a full-library search.</param>
    /// <returns>The user-facing search scope label.</returns>
    private static string GetSearchScopeText(OrynivoServerSettings? server, bool hasSelectedSourceFilter) =>
        server is not null
            ? string.Format(LocalizationManager.Current.SearchScopeServer,
                GetLibraryServerLabel(server))
            : hasSelectedSourceFilter
                ? LocalizationManager.Current.SearchScopeSelectedSources
                : LocalizationManager.Current.SearchScopeFullLibrary;

    /// <summary>Uses the same strict outcome and cancellation path for a server-scoped search.</summary>
    /// <param name="query">Search text; empty restores the server track list.</param>
    /// <returns>A task completing after publication or abandonment.</returns>
    private Task ShowOrynivoSearchResultsAsync(string query) => _activeOrynivoServer is { } server
        ? ShowLibrarySearchResultsAsync(query, server)
        : Task.CompletedTask;

    private static Dictionary<long, float> BuildEntityScores(
        IReadOnlyDictionary<long, long> trackToEntityIds,
        IReadOnlyDictionary<long, float> trackScores)
    {
        var result = new Dictionary<long, float>();
        foreach (var (trackId, entityId) in trackToEntityIds)
        {
            if (!trackScores.TryGetValue(trackId, out var score))
                continue;
            if (!result.TryGetValue(entityId, out var existing) || score > existing)
                result[entityId] = score;
        }
        return result;
    }

    private static Dictionary<long, float> MergeSearchScores(params IReadOnlyDictionary<long, float>[] sources)
    {
        var result = new Dictionary<long, float>();
        foreach (var source in sources)
        {
            foreach (var (id, score) in source)
            {
                if (!result.TryGetValue(id, out var existing) || score > existing)
                    result[id] = score;
            }
        }
        return result;
    }

    private static List<ContentRow> SortBySearchScore(
        IEnumerable<ContentRow> rows,
        IReadOnlyDictionary<long, float> scores)
        => rows
            .OrderByDescending(row => row.Id is long id && scores.TryGetValue(id, out var score) ? score : 0)
            .ThenBy(row => row.Title ?? string.Empty, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static ContentRow ToAlbumContentRow(AlbumInfo a) => new()
    {
        Id = a.Id,
        AlbumId = a.Id,
        Title = string.IsNullOrEmpty(a.Album) ? LocalizationManager.Current.Unknown : a.Album,
        Artist = string.IsNullOrEmpty(a.DisplayArtist) ? null : a.DisplayArtist,
        Year = a.Year?.ToString(),
        ArtworkPath = a.ArtworkPath,
        ThumbnailPath = a.ThumbnailPath,
        IsFavorite = a.IsFavorite,
        EntityType = "Album"
    };

    private static ContentRow ToArtistContentRow(ArtistInfo a) => new()
    {
        Id = a.Id,
        ArtistId = a.Id,
        Title = string.IsNullOrEmpty(a.Artist) ? LocalizationManager.Current.Unknown : a.Artist,
        IsFavorite = a.IsFavorite,
        ArtworkPath = a.ImagePath,
        ThumbnailPath = a.ImagePath,
        Biography = a.Biography,
        SourceUrl = a.SourceUrl,
        ProfileLanguage = a.ProfileLanguage,
        ProfileFetchedAt = a.ProfileFetchedAt,
        ImageIsManual = a.ImageIsManual,
        EntityType = "Artist"
    };

    private void ApplySearchColumns()
    {
        ConfigureSearchGrid(SearchTracksDataGrid,
            (LocalizationManager.Current.Title, nameof(ContentRow.Title), 150, "title", true),
            (LocalizationManager.Current.Artist, nameof(ContentRow.Artist), 180, "artist", false),
            (LocalizationManager.Current.Album, nameof(ContentRow.Album), 220, "album", false),
            (LocalizationManager.Current.Duration, nameof(ContentRow.Duration), 76, "duration", true),
            (LocalizationManager.Current.Format, nameof(ContentRow.Format), 80, "format", false),
            (LocalizationManager.Current.AlbumArtist, nameof(ContentRow.AlbumArtist), 180, "albumArtist", false),
            (LocalizationManager.Current.Year, nameof(ContentRow.Year), 80, "year", false),
            (LocalizationManager.Current.Genre, nameof(ContentRow.Genre), 150, "genre", false),
            (LocalizationManager.Current.Bitrate, nameof(ContentRow.Bitrate), 100, "bitrate", false),
            (LocalizationManager.Current.SampleRate, nameof(ContentRow.SampleRate), 110, "sampleRate", false),
            (LocalizationManager.Current.BitDepth, nameof(ContentRow.BitDepth), 90, "bitDepth", false),
            (LocalizationManager.Current.Composer, nameof(ContentRow.Composer), 180, "composer", false),
            (LocalizationManager.Current.FileName, nameof(ContentRow.FileName), 220, "fileName", false));
        ConfigureSearchGrid(SearchAlbumsDataGrid,
            (LocalizationManager.Current.Album, nameof(ContentRow.Title), 260, "album", true),
            (LocalizationManager.Current.AlbumArtist, nameof(ContentRow.Artist), 220, "artist", true),
            (LocalizationManager.Current.Year, nameof(ContentRow.Year), 90, "year", true));
        ConfigureSearchGrid(SearchArtistsDataGrid,
            (LocalizationManager.Current.Artist, nameof(ContentRow.Title), 320, "artist", true));
    }

    /// <summary>Creates a wrapped source label that remains legible in a narrow search grid.</summary>
    /// <returns>The searchable, sortable source context column.</returns>
    private DataGridTemplateColumn CreateSearchSourceColumn() => new()
    {
        Header = LocalizationManager.Current.SourceColumn,
        SortMemberPath = nameof(ContentRow.SourceName),
        Width = new DataGridLength(88),
        MinWidth = 76,
        Tag = "source",
        IsVisible = true,
        CellTemplate = new FuncDataTemplate<ContentRow>((_, _) =>
        {
            var label = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.Bind(TextBlock.TextProperty, new Binding(".")
            {
                Converter = new FuncValueConverter<ContentRow, string>(GetSearchSourceLabel)
            });
            return label;
        })
    };

    /// <summary>Formats the artist and album displayed beneath a search track title.</summary>
    /// <param name="row">Track result supplying optional context.</param>
    /// <returns>Artist and album names separated by a centered dot.</returns>
    private static string GetSearchTrackContext(ContentRow? row)
    {
        if (row is null)
            return string.Empty;
        var details = new[] { row.Artist, row.Album }
            .Where(value => !string.IsNullOrWhiteSpace(value));
        return string.Join(" · ", details);
    }

    /// <summary>Creates a wrapping track title with artist and album as supporting context.</summary>
    /// <param name="header">Localized title column heading.</param>
    /// <returns>A star-sized title column with readable contextual text.</returns>
    private DataGridTemplateColumn CreateSearchTrackTitleColumn(string header) => new()
    {
        Header = header,
        SortMemberPath = nameof(ContentRow.Title),
        Width = new DataGridLength(1, DataGridLengthUnitType.Star),
        MinWidth = 130,
        CellTemplate = new FuncDataTemplate<ContentRow>((_, _) =>
        {
            var title = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeight.SemiBold
            };
            title.Bind(TextBlock.TextProperty, new Binding(nameof(ContentRow.Title)));
            var context = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Foreground = FindResource<IBrush>("AppSecondaryTextBrush"),
                FontSize = 12
            };
            context.Bind(TextBlock.TextProperty, new Binding(".")
            {
                Converter = new FuncValueConverter<ContentRow, string>(GetSearchTrackContext)
            });
            var panel = new StackPanel
            {
                Spacing = 2,
                Margin = new Thickness(0, 7),
                VerticalAlignment = VerticalAlignment.Center
            };
            panel.Children.Add(title);
            panel.Children.Add(context);
            return panel;
        })
    };

    private void ConfigureSearchGrid(
        DataGrid grid,
        params (string Header, string Binding, double Width, string Key, bool DefaultVisible)[] columns)
    {
        var widthKey = grid.Name switch
        {
            nameof(SearchTracksDataGrid) => "SearchTracks",
            nameof(SearchAlbumsDataGrid) => "SearchAlbums",
            _ => "SearchArtists"
        };
        var useDefaultOrder = !_settings.DataGridColumnOrders.ContainsKey(widthKey);
        CaptureColumnWidths(widthKey, grid);
        grid.Columns.Clear();
        grid.Columns.Add(CreateFavoriteColumn());
        grid.Columns.Add(CreateSearchSourceColumn());
        foreach (var column in columns)
        {
            if (grid == SearchTracksDataGrid && column.Key == "title")
            {
                var titleColumn = CreateSearchTrackTitleColumn(column.Header);
                titleColumn.Tag = column.Key;
                titleColumn.IsVisible = column.DefaultVisible;
                grid.Columns.Add(titleColumn);
                continue;
            }
            var entityType = grid == SearchArtistsDataGrid && column.Binding == nameof(ContentRow.Title)
                ? "Artist"
                : grid == SearchAlbumsDataGrid && column.Binding == nameof(ContentRow.Title)
                    ? "Album"
                    : column.Binding == nameof(ContentRow.Artist)
                        ? "Artist"
                        : column.Binding == nameof(ContentRow.Album)
                            ? "Album"
                            : null;
            DataGridColumn dataGridColumn = entityType is null
                ? new DataGridTextColumn
                {
                    Header = column.Header,
                    Binding = new Binding(column.Binding),
                    SortMemberPath = GetContentRowSortMemberPath(column.Binding),
                    Width = new DataGridLength(column.Width),
                    Tag = column.Key,
                    IsVisible = column.DefaultVisible
                }
                : CreateEntityLinkColumn(column.Header, column.Binding, column.Width, false, entityType);
            dataGridColumn.Tag = column.Key;
            dataGridColumn.IsVisible = column.DefaultVisible;
            grid.Columns.Add(dataGridColumn);
        }
        DataGridColumnChooser.Apply(grid, widthKey, _settings);
        RestoreColumnWidths(widthKey, grid);
        if (grid == SearchTracksDataGrid)
        {
            var duration = grid.Columns.Single(column => Equals(column.Tag, "duration"));
            duration.MinWidth = 72;
            if (useDefaultOrder)
                duration.DisplayIndex = 3;
        }
    }

    /// <summary>Displays local and server provenance in words for search result rows.</summary>
    private static string GetSearchSourceLabel(ContentRow? row)
    {
        if (row is null)
            return string.Empty;

        var strings = LocalizationManager.Current;
        if (row.LogicalAlbumParts is { Count: > 0 } parts)
            return string.Join(" + ", parts.Select(part => part.Server is { } server
                ? GetLibraryServerLabel(server) : strings.LocalSource).Distinct(StringComparer.CurrentCultureIgnoreCase));

        if (row.EntityType == "UnifiedArtist")
            return row.OrynivoServer is null
                ? $"{strings.LocalSource} + {strings.OrynivoServerDialogTitle}" : strings.OrynivoServerDialogTitle;

        return row.OrynivoServer is { } owner ? GetLibraryServerLabel(owner) : strings.LocalSource;
    }
}
