using System.Collections.Frozen;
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
/// Track facet filters and unified smart-playlist criteria, candidates, and
/// resolution for <see cref="MainWindow"/>.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Owns the current popup count request until closure or navigation.</summary>
    private CancellationTokenSource? _trackFilterPopupCts;
    private List<TrackFacetInfo>? _trackFilterPopupFacets;

    private async void TrackFilterButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (TrackFilterPopup.IsOpen)
        {
            TrackFilterPopup.IsOpen = false;
            return;
        }

        TrackFilterPopup.Closed -= TrackFilterPopup_OnClosed;
        TrackFilterPopup.Closed += TrackFilterPopup_OnClosed;
        TrackFilterPopup.IsOpen = true;
        await RefreshTrackFilterPopupAsync();
    }

    /// <summary>Cancels facet work when light dismissal closes the popup.</summary>
    /// <param name="sender">The popup.</param>
    /// <param name="e">The close event.</param>
    private void TrackFilterPopup_OnClosed(object? sender, EventArgs e) =>
        CancelTrackFilterPopupLoad();

    /// <summary>Closes the filter popup and revokes pending count publication.</summary>
    private void CancelTrackFilterPopupLoad()
    {
        var previous = _trackFilterPopupCts;
        _trackFilterPopupCts = null;
        _trackFilterPopupFacets = null;
        TrackFilterPopup.IsOpen = false;
        previous?.Cancel();
    }

    /// <summary>Shows loading immediately and publishes only the current open request.</summary>
    /// <param name="preserveOptions">Whether existing options stay usable during recounting.</param>
    /// <returns>The asynchronous count refresh.</returns>
    private async Task RefreshTrackFilterPopupAsync(bool preserveOptions = false)
    {
        if (!TrackFilterPopup.IsOpen)
            return;

        var previous = _trackFilterPopupCts;
        using var request = new CancellationTokenSource();
        _trackFilterPopupCts = request;
        previous?.Cancel();
        var favoritesOnly = _trackFavoritesOnly;
        var genres = _selectedTrackGenres.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        var formats = _selectedTrackFormats.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        var bitrates = _selectedTrackBitrates.ToFrozenSet();
        var sources = _selectedTrackSources.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        var sourceNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var server in _settings.OrynivoServers ?? [])
            sourceNames.TryAdd(GetServerSourceKey(server.Id), server.Name);
        sourceNames[LocalSourceKey] = LocalizationManager.Current.LocalSource;
        bool Matches(TrackFacetInfo facet, string dimension)
        {
            request.Token.ThrowIfCancellationRequested();
            return TrackFacetFilterSnapshot.Matches(
                facet, favoritesOnly, genres, formats, bitrates, sources, dimension);
        }
        if (!preserveOptions)
        {
            TrackFilterPanel.Children.Clear();
            TrackFilterPanel.Children.Add(new TextBlock
            {
                Text = LocalizationManager.Current.MusicBrainzLoadingRating,
                Foreground = FindResource<IBrush>("AppMutedTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8)
            });
        }
        try
        {
            var facets = preserveOptions && _trackFilterPopupFacets is { } existing
                ? existing
                : await BuildTrackFilterFacetsAsync(request.Token);
            var counts = await Task.Run(() =>
            {
                request.Token.ThrowIfCancellationRequested();
                var favorites = facets.Count(f => f.IsFavorite && Matches(f, "favorite"));
                var genreCounts = BuildGenreFacetCounts(facets, Matches, genres).ToArray();
                var formatCounts = BuildStringFacetCounts(facets, f => f.Format, "format", Matches, formats).ToArray();
                var bitrateCounts = BuildBitrateFacetCounts(facets, Matches, bitrates).ToArray();
                var sourceCounts = BuildSourceFacetCounts(facets, Matches, sources,
                    key => sourceNames.GetValueOrDefault(key, key)).ToArray();
                request.Token.ThrowIfCancellationRequested();
                return (favorites, genreCounts, formatCounts, bitrateCounts, sourceCounts);
            }, request.Token);
            if (!ReferenceEquals(_trackFilterPopupCts, request) || request.IsCancellationRequested ||
                !TrackFilterPopup.IsOpen)
                return;

            _trackFilterPopupFacets = facets;
            RenderTrackFilterPopup(counts.favorites, counts.genreCounts, counts.formatCounts,
                counts.bitrateCounts, counts.sourceCounts, focusFirst: TrackFilterButton.IsFocused);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            if (ReferenceEquals(_trackFilterPopupCts, request))
                _trackFilterPopupCts = null;
        }
    }

    /// <summary>Publishes precomputed counts while restoring the focused option.</summary>
    /// <param name="favoriteCount">Matching favorite tracks.</param>
    /// <param name="genres">Genre counts.</param>
    /// <param name="formats">Audio format counts.</param>
    /// <param name="bitrates">Bitrate counts.</param>
    /// <param name="sources">Source counts.</param>
    /// <param name="focusFirst">Whether keyboard opening focuses the first option.</param>
    private void RenderTrackFilterPopup(int favoriteCount,
        KeyValuePair<string, int>[] genres, KeyValuePair<string, int>[] formats,
        KeyValuePair<int, int>[] bitrates, KeyValuePair<string, int>[] sources,
        bool focusFirst = false)
    {
        var focusedOption = FocusManager?.GetFocusedElement() as CheckBox;
        var focusedKey = focusedOption?.GetVisualAncestors().Contains(TrackFilterPanel) == true
            ? focusedOption.Tag
            : null;
        TrackFilterPanel.Children.Clear();
        AddTrackFilterCheckBox(
            TrackFilterPanel,
            LocalizationManager.Current.Favorites,
            favoriteCount,
            _trackFavoritesOnly,
            isChecked => _trackFavoritesOnly = isChecked, ("favorite", ""));

        var genreSection = AddTrackFilterSection(LocalizationManager.Current.Genre);
        foreach (var option in genres)
            AddTrackFilterCheckBox(
                genreSection,
                option.Key,
                option.Value,
                _selectedTrackGenres.Contains(option.Key),
                isChecked => ToggleSelection(_selectedTrackGenres, option.Key, isChecked), ("genre", option.Key));

        var audioTypeSection = AddTrackFilterSection(LocalizationManager.Current.AudioTypes);
        foreach (var option in formats)
            AddTrackFilterCheckBox(
                audioTypeSection,
                option.Key.ToUpperInvariant(),
                option.Value,
                _selectedTrackFormats.Contains(option.Key),
                isChecked => ToggleSelection(_selectedTrackFormats, option.Key, isChecked), ("format", option.Key));

        var bitrateSection = AddTrackFilterSection(LocalizationManager.Current.Bitrate);
        foreach (var option in bitrates)
            AddTrackFilterCheckBox(
                bitrateSection,
                $"{option.Key:N0} kbps",
                option.Value,
                _selectedTrackBitrates.Contains(option.Key),
                isChecked => ToggleSelection(_selectedTrackBitrates, option.Key, isChecked), ("bitrate", option.Key));

        var sourceSection = AddTrackFilterSection(LocalizationManager.Current.SourceColumn);
        foreach (var option in sources)
            AddTrackFilterCheckBox(
                sourceSection,
                GetSourceDisplayName(option.Key),
                option.Value,
                _selectedTrackSources.Contains(option.Key),
                isChecked =>
                {
                    ToggleSelection(_selectedTrackSources, option.Key, isChecked);
                    UpdateSearchScopePresentation();
                }, ("source", option.Key));

        var firstOption = TrackFilterPanel.Children.OfType<CheckBox>().First();
        if (focusedKey is not null)
        {
            var panels = new[] { TrackFilterPanel, genreSection, audioTypeSection, bitrateSection, sourceSection };
            var replacement = panels.SelectMany(panel => panel.Children.OfType<CheckBox>())
                .FirstOrDefault(checkBox => Equals(checkBox.Tag, focusedKey));
            (replacement ?? firstOption).Focus(NavigationMethod.Tab);
        }
        else if (focusFirst)
            firstOption.Focus(NavigationMethod.Tab);
    }

    private void TrackFilterPanel_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        CancelTrackFilterPopupLoad();
        TrackFilterButton.Focus(NavigationMethod.Tab);
        e.Handled = true;
    }

    /// <summary>Loads local facets and at most four independent servers concurrently.</summary>
    /// <param name="cancellationToken">Cancellation for a closed or superseded popup.</param>
    /// <returns>Available facet metadata in source order.</returns>
    private async Task<List<TrackFacetInfo>> BuildTrackFilterFacetsAsync(CancellationToken cancellationToken)
    {
        if (_orynivoTrackFacets is not null)
            return _orynivoTrackFacets;

        var includeServers = _currentTopLevelTag == "Tracks";
        var servers = includeServers
            ? (_settings.OrynivoServers ?? []).Select(server => new OrynivoServerSettings
            {
                Id = server.Id,
                Name = server.Name,
                BaseUrl = server.BaseUrl,
                ApiKey = server.ApiKey,
                ProfileId = server.ProfileId
            }).ToArray()
            : [];
        var localTask = Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var db = AudioDatabase.OpenDefault();
                return db.GetTrackFacets();
            }
            catch
            {
                return [];
            }
        }, cancellationToken);
        using var concurrency = new SemaphoreSlim(4);
        var remoteTasks = servers.Select(async server =>
        {
            await concurrency.WaitAsync(cancellationToken);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(8));
                var serverFacets = await _orynivoClient.GetTrackFacetsAsync(server, timeout.Token);
                cancellationToken.ThrowIfCancellationRequested();
                return serverFacets.Select(facet => facet with
                {
                    IsFavorite = IsOrynivoFavorite(server, "Track", facet.Id),
                    SourceKey = GetServerSourceKey(server.Id)
                }).ToList();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Unavailable servers simply do not contribute filter counts.
                return new List<TrackFacetInfo>();
            }
            finally
            {
                concurrency.Release();
            }
        }).ToArray();
        // Observe every operation before disposing shared concurrency ownership.
        await Task.WhenAll(remoteTasks.Cast<Task>().Append(localTask));
        cancellationToken.ThrowIfCancellationRequested();
        var facets = await localTask;
        foreach (var remoteTask in remoteTasks)
            facets.AddRange(await remoteTask);
        return facets;
    }

    private StackPanel AddTrackFilterSection(string title)
    {
        var content = new StackPanel();
        var expander = new Expander
        {
            Header = title,
            Content = content,
            IsExpanded = _expandedTrackFilterSections.Contains(title),
            Margin = TrackFilterPanel.Children.Count == 0 ? new Thickness(0, 0, 0, 0) : new Thickness(0, 8, 0, 0),
            Theme = FindResource<ControlTheme>("TrackFilterExpanderTheme")
        };
        expander.Expanded += (_, _) => _expandedTrackFilterSections.Add(title);
        expander.Collapsed += (_, _) => _expandedTrackFilterSections.Remove(title);
        TrackFilterPanel.Children.Add(expander);
        return content;
    }

    private void AddTrackFilterCheckBox(StackPanel section, string label, int count, bool isChecked,
        Action<bool> update, (string Dimension, object Value) key)
    {
        var content = new Grid();
        content.Margin = new Thickness(8, 0, 0, 0);
        content.HorizontalAlignment = HorizontalAlignment.Stretch;
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        content.Children.Add(new TextBlock
        {
            Text = label,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = FindResource<IBrush>("AppPrimaryTextBrush")
        });
        var countText = new TextBlock
        {
            Text = count.ToString("N0"),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = FindResource<IBrush>("AppMutedTextBrush")
        };
        Grid.SetColumn(countText, 1);
        content.Children.Add(countText);

        var checkBox = new CheckBox
        {
            Content = content,
            Tag = key,
            IsChecked = isChecked,
            MinHeight = 24,
            Padding = new Thickness(8, 0),
            Margin = new Thickness(0, 6, 0, 6),
            Foreground = FindResource<IBrush>("AppPrimaryTextBrush"),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Theme = FindResource<ControlTheme>("HeaderCheckBoxTheme")
        };
        Avalonia.Automation.AutomationProperties.SetName(checkBox, label);
        ToolTip.SetTip(checkBox, label);
        checkBox.IsCheckedChanged += async (_, _) => await OnTrackFilterChangedAsync(update, checkBox.IsChecked == true);
        section.Children.Add(checkBox);
    }

    private async Task OnTrackFilterChangedAsync(Action<bool> update, bool isChecked)
    {
        update(isChecked);
        var popupRefresh = RefreshTrackFilterPopupAsync(preserveOptions: true);
        if (_orynivoTrackFacets is not null && _activeOrynivoServer is not null)
        {
            await ApplyOrynivoTrackFiltersAsync();
        }
        else if (_currentTopLevelTag == "Tracks")
        {
            await BindLocalRowsAndStartRemoteAppendAsync("Tracks");
            UpdateSaveSmartPlaylistButtonState();
        }
        else
        {
            var rows = await Task.Run(GetFilteredTrackRows);
            ContentDataGrid.ItemsSource = rows;
            UpdateAlphabetIndex(rows, true);
            ContentCountTextBlock.Text = LocalizationManager.FormatEntryCount(rows.Count);
            UpdateSaveSmartPlaylistButtonState();
        }
        await popupRefresh;
    }

    private static void ToggleSelection<T>(HashSet<T> values, T value, bool isChecked)
    {
        if (isChecked)
            values.Add(value);
        else
            values.Remove(value);
    }

    /// <summary>Evaluates live facets using the same rules as captured asynchronous search filters.</summary>
    /// <param name="facet">Track facet metadata.</param>
    /// <param name="ignoredDimension">Optional dimension omitted from option counts.</param>
    /// <returns>Whether the non-ignored dimensions match.</returns>
    private bool MatchesTrackFilters(TrackFacetInfo facet, string? ignoredDimension = null) =>
        TrackFacetFilterSnapshot.Matches(facet, _trackFavoritesOnly, _selectedTrackGenres,
            _selectedTrackFormats, _selectedTrackBitrates, _selectedTrackSources, ignoredDimension);

    /// <summary>Maps compact remote metadata to the shared criteria model with a transient identity.</summary>
    /// <param name="id">Negative runtime candidate ID.</param>
    /// <param name="track">Captured provider metadata and personal favorite state.</param>
    /// <param name="sourceKey">Opaque owning playlist provider key.</param>
    /// <returns>A compact criteria candidate without a playback URL.</returns>
    private static SmartPlaylistTrackInfo ToSmartPlaylistCandidate(long id, LibraryCatalogTrack track, string sourceKey) =>
        new(
            id,
            track.IsFavorite,
            track.Genre,
            track.Format,
            track.Bitrate,
            track.Year,
            track.Artist,
            track.Album,
            track.Duration,
            track.AddedAt ?? 0,
            PlayCount: 0,
            LastPlayedAt: null,
            track.SortTitle?.Trim() ?? track.Title?.Trim() ?? track.FileName.Trim(),
            sourceKey);

    private bool HasActiveFilters =>
        _trackFavoritesOnly || _selectedTrackGenres.Count > 0 ||
        _selectedTrackFormats.Count > 0 || _selectedTrackBitrates.Count > 0 ||
        _selectedTrackSources.Count > 0;

    private void UpdateSaveSmartPlaylistButtonState()
    {
        // A smart playlist can also capture just the search text, so the save action stays
        // available when the Tracks search box holds a query even without facet filters.
        SaveSmartPlaylistButton.IsEnabled =
            HasActiveFilters || !string.IsNullOrWhiteSpace(SearchTextBox.Text);
    }

    /// <summary>
    /// Builds smart-playlist criteria from the currently active Tracks facet filters.
    /// Shared by the local and remote Orynivo Server smart-playlist save paths.
    /// </summary>
    /// <returns>The criteria mirroring the active favourite/genre/format/bitrate facets.</returns>
    private SmartPlaylistCriteria BuildCurrentTrackFilterCriteria() => new()
    {
        FavoritesOnly = _trackFavoritesOnly,
        SearchText = string.IsNullOrWhiteSpace(SearchTextBox.Text) ? null : SearchTextBox.Text.Trim(),
        Genres = [.. _selectedTrackGenres.OrderBy(g => g)],
        Formats = [.. _selectedTrackFormats.OrderBy(f => f)],
        Bitrates = [.. _selectedTrackBitrates.OrderBy(b => b)],
        SourceKeys = [.. _selectedTrackSources.OrderBy(s => s)]
    };

    private async void SaveSmartPlaylistButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new NewPlaylistDialog();
        if (await dialog.ShowDialog<bool>(this) == false || string.IsNullOrWhiteSpace(dialog.PlaylistName))
            return;

        var json = JsonSerializer.Serialize(BuildCurrentTrackFilterCriteria());
        var name = dialog.PlaylistName.Trim();

        // Remote Tracks view: persist the smart playlist on the active server.
        if (_orynivoTrackFacets is not null && _activeOrynivoServer is { } server)
        {
            var created = await _orynivoClient.CreateSmartPlaylistAsync(server, name, json);
            if (created is null)
            {
                StatusTextBlock.Text = LocalizationManager.Current.OrynivoConnectionFailed;
                return;
            }

            LoadOrynivoServerNavigation();
            StatusTextBlock.Text = string.Format(LocalizationManager.Current.SmartPlaylistSaved, name);
            return;
        }

        try
        {
            using var db = AudioDatabase.OpenDefault();
            db.CreateSmartPlaylist(name, json);
        }
        catch { return; }

        LoadNavPlaylists();
        StatusTextBlock.Text = string.Format(LocalizationManager.Current.SmartPlaylistSaved, name);
    }

    /// <summary>Counts genre options against copied selections.</summary>
    /// <param name="facets">Captured facet metadata.</param>
    /// <param name="matches">Evaluates captured selections excluding one dimension.</param>
    /// <param name="selectedValues">Selected values retained with zero matches.</param>
    /// <returns>Sorted option counts.</returns>
    private static IEnumerable<KeyValuePair<string, int>> BuildGenreFacetCounts(IEnumerable<TrackFacetInfo> facets,
        Func<TrackFacetInfo, string, bool> matches, IEnumerable<string> selectedValues)
    {
        var counts = facets
            .Where(f => matches(f, "genre"))
            .SelectMany(f => SplitGenres(f.Genre))
            .GroupBy(g => g, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        foreach (var selected in selectedValues)
            counts.TryAdd(selected, 0);
        return counts
            .Select(x => new KeyValuePair<string, int>(x.Key, x.Value))
            .OrderBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase);
    }

    /// <summary>Counts audio format options against copied selections.</summary>
    /// <param name="facets">Captured facet metadata.</param>
    /// <param name="selector">Selects the format value.</param>
    /// <param name="ignoredDimension">Dimension excluded from matching.</param>
    /// <param name="matches">Evaluates captured selections excluding one dimension.</param>
    /// <param name="selectedValues">Selected values retained with zero matches.</param>
    /// <returns>Sorted option counts.</returns>
    private static IEnumerable<KeyValuePair<string, int>> BuildStringFacetCounts(
        IEnumerable<TrackFacetInfo> facets,
        Func<TrackFacetInfo, string?> selector,
        string ignoredDimension, Func<TrackFacetInfo, string, bool> matches, IEnumerable<string> selectedValues)
    {
        var counts = facets
            .Where(f => matches(f, ignoredDimension))
            .Select(selector)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .GroupBy(value => value!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        foreach (var selected in selectedValues)
            counts.TryAdd(selected, 0);
        return counts
            .Select(x => new KeyValuePair<string, int>(x.Key, x.Value))
            .OrderBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase);
    }

    /// <summary>Counts bitrate options against copied selections.</summary>
    /// <param name="facets">Captured facet metadata.</param>
    /// <param name="matches">Evaluates captured selections excluding one dimension.</param>
    /// <param name="selectedValues">Selected values retained with zero matches.</param>
    /// <returns>Sorted option counts.</returns>
    private static IEnumerable<KeyValuePair<int, int>> BuildBitrateFacetCounts(IEnumerable<TrackFacetInfo> facets,
        Func<TrackFacetInfo, string, bool> matches, IEnumerable<int> selectedValues)
    {
        var counts = facets
            .Where(f => matches(f, "bitrate"))
            .Where(f => f.Bitrate.HasValue)
            .GroupBy(f => f.Bitrate!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        foreach (var selected in selectedValues)
            counts.TryAdd(selected, 0);
        return counts
            .Select(x => new KeyValuePair<int, int>(x.Key, x.Value))
            .OrderBy(x => x.Key);
    }

    /// <summary>Counts and sorts source options using captured labels.</summary>
    /// <param name="facets">Captured facet metadata.</param>
    /// <param name="sourceDisplayName">Resolves captured source labels.</param>
    /// <param name="matches">Evaluates captured selections excluding one dimension.</param>
    /// <param name="selectedValues">Selected values retained with zero matches.</param>
    /// <returns>Sorted option counts.</returns>
    private static IEnumerable<KeyValuePair<string, int>> BuildSourceFacetCounts(IEnumerable<TrackFacetInfo> facets,
        Func<TrackFacetInfo, string, bool> matches, IEnumerable<string> selectedValues,
        Func<string, string> sourceDisplayName)
    {
        var counts = facets
            .Where(f => matches(f, "source"))
            .GroupBy(f => f.SourceKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        foreach (var selected in selectedValues)
            counts.TryAdd(selected, 0);
        return counts
            .Select(x => new KeyValuePair<string, int>(x.Key, x.Value))
            .OrderBy(x => sourceDisplayName(x.Key), StringComparer.CurrentCultureIgnoreCase);
    }

    private string GetSourceDisplayName(string sourceKey)
    {
        if (string.Equals(sourceKey, LocalSourceKey, StringComparison.OrdinalIgnoreCase))
            return LocalizationManager.Current.LocalSource;
        const string serverPrefix = "server:";
        if (sourceKey.StartsWith(serverPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var serverId = sourceKey[serverPrefix.Length..];
            var server = _settings.OrynivoServers?.FirstOrDefault(item =>
                string.Equals(item.Id, serverId, StringComparison.OrdinalIgnoreCase));
            if (server is not null)
                return server.Name;
        }

        return sourceKey;
    }

    private static IEnumerable<string> SplitGenres(string? genre)
        => string.IsNullOrWhiteSpace(genre)
            ? []
            : genre.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
