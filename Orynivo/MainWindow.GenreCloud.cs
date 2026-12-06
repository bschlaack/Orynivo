using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Orynivo.Controls;
using Orynivo.Library;
using Orynivo.Localization;
using Orynivo.Streaming;
using SkiaSharp;
using System.Security.Cryptography;
using System.Text;

namespace Orynivo;

public partial class MainWindow
{
    private sealed record GenreCloudSource(
        OrynivoServerSettings? Server,
        GenreCloudSnapshot Snapshot);

    private sealed record GenreCloudCandidate(
        OrynivoServerSettings? Server,
        GenreCloudTrackCandidate Track,
        double Score);

    private sealed record GenreCloudBackgroundImageSource(
        bool IsRemote,
        string Location);

    /// <summary>Immutable data required to render one previously resolved Genre Cloud level.</summary>
    /// <param name="Nodes">Merged taxonomy nodes for the level.</param>
    /// <param name="TrackRows">Ranked playable track recommendations.</param>
    /// <param name="AlbumRows">Distinct album recommendations resolved from the tracks.</param>
    private sealed record GenreCloudViewSnapshot(
        List<GenreCloudNode> Nodes,
        List<ContentRow> TrackRows,
        List<ContentRow> AlbumRows);

    /// <summary>One bounded in-memory Genre Cloud cache entry.</summary>
    /// <param name="Snapshot">Resolved view data.</param>
    /// <param name="LastAccessUtc">Last access time used for least-recently-used eviction.</param>
    /// <param name="Generation">Catalog generation when this snapshot completed.</param>
    private sealed record GenreCloudViewCacheEntry(
        GenreCloudViewSnapshot Snapshot,
        DateTimeOffset LastAccessUtc,
        int Generation);

    private static readonly TimeSpan GenreCloudBackgroundLifetime = TimeSpan.FromHours(24);
    private const int GenreCloudBackgroundMaximumImages = 32;
    private const int GenreCloudBackgroundHeight = 400;
    private const int GenreCloudViewCacheMaximumEntries = 16;

    private readonly NavigationLoadOwnership _genreCloudLoads = new();
    private CancellationTokenSource? _genreCloudCts;
    private string? _genreCloudSelectedKey;
    private List<GenreCloudNode> _genreCloudNodes = [];
    private List<ContentRow> _genreCloudTrackRows = [];
    private List<ContentRow> _genreCloudAlbumRows = [];
    private readonly object _genreCloudViewCacheSync = new();
    private readonly Dictionary<string, GenreCloudViewCacheEntry> _genreCloudViewCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Task<GenreCloudViewSnapshot>> _genreCloudViewLoads = new(StringComparer.Ordinal);
    private Task<List<TrackFacetInfo>>? _genreCloudLocalFacets;
    private int _genreCloudCatalogGeneration;
    private int _genreCloudNodeBindingVersion;

    /// <summary>Starts Infinite Mix with every complete genre branch represented by the current cloud level.</summary>
    private async void GenreCloudInfiniteMixButton_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (_infiniteMixLoading)
            return;

        var representedKeys = string.IsNullOrWhiteSpace(_genreCloudSelectedKey)
            ? _genreCloudNodes.Select(node => node.Key).ToList()
            : [_genreCloudSelectedKey];
        if (representedKeys.Count == 0)
            return;

        var profile = CloneInfiniteMixSettings(_settings.InfiniteMix);
        profile.IncludedGenres = representedKeys;
        if (!await EditInfiniteMixSettingsAsync(profile))
            return;

        StopInfiniteMix();
        await StartInfiniteMixAsync(editSettings: false);
    }

    /// <summary>Abandons foreground cloud publication without cancelling shared snapshot work.</summary>
    private void CancelGenreCloudViewLoad()
    {
        HideGenreCloudLoading();
        _genreCloudLoads.Invalidate();
        CancelAndDispose(ref _genreCloudCts);
    }

    /// <summary>Loads and renders one level owned by the current navigation.</summary>
    /// <param name="parentKey">Selected taxonomy key, or <see langword="null"/> for the root.</param>
    /// <param name="isParentCurrent">Optional ownership of the enclosing top-level load.</param>
    /// <returns>A task completing after publication or abandonment.</returns>
    private async Task ShowGenreCloudAsync(string? parentKey, Func<bool>? isParentCurrent = null)
    {
        if (!_navigationRestores.TryAdmitNavigation()) return;
        var restoreContext = _navigationRestores.Context;
        var previousCancellation = _genreCloudCts;
        _genreCloudCts = new CancellationTokenSource();
        var cancellationToken = _genreCloudCts.Token;
        var request = _genreCloudLoads.Begin(cancellationToken);
        var cacheKey = CreateGenreCloudViewCacheKey(parentKey);
        var generation = Volatile.Read(ref _genreCloudCatalogGeneration);
        bool OwnsAdmission() => _genreCloudLoads.IsCurrent(request) &&
            generation == Volatile.Read(ref _genreCloudCatalogGeneration) &&
            (isParentCurrent is null || isParentCurrent()) &&
            (restoreContext is null || _navigationRestores.IsCurrent(restoreContext)) &&
            string.Equals(CreateGenreCloudViewCacheKey(parentKey), cacheKey, StringComparison.Ordinal);
        bool CanPublish() => OwnsAdmission() && _currentTopLevelTag == "GenreCloud" &&
            GenreCloudPanel.IsVisible && string.Equals(_genreCloudSelectedKey, parentKey, StringComparison.Ordinal);
        if (isParentCurrent is null)
        {
            // Branch and mode actions replace the enclosing root load without
            // cancelling their newly admitted foreground request.
            _topLevelViewLoads.Invalidate();
            var previousTopLevelCancellation = _topLevelViewCts;
            _topLevelViewCts = null;
            CancelAndDispose(ref previousTopLevelCancellation);
        }
        CancelAndDispose(ref previousCancellation);
        if (!OwnsAdmission()) return;
        var hasCachedView = IsGenreCloudViewCached(parentKey);
        _genreCloudSelectedKey = parentKey;
        if (!CanPublish()) return;
        if (!hasCachedView)
            BeginGenreCloudLoading(request, $"{generation};{cacheKey}", CanPublish);
        try
        {
            if (!hasCachedView)
            {
                var preview = await ReadViewPreviewAsync<PreviewCloud>(ViewPreviewIdentity(), "cloud;" + (parentKey ?? "<root>"));
                if (!CanPublish()) return;
                if (preview is not null)
                {
                    var retained = new GenreCloudViewSnapshot(preview.Nodes,
                        RestorePreviewRows(preview.Tracks), RestorePreviewRows(preview.Albums));
                    lock (_genreCloudViewCacheSync)
                    {
                        _genreCloudViewCache[cacheKey] = new(retained, DateTimeOffset.UtcNow, -1);
                        TrimGenreCloudViewCache();
                    }
                    hasCachedView = true;
                }
            }
            // Keep the previous image until this level has data to publish.
            // A cached level is synchronous; a cold level paints its shell first.
            GenreCloudPanel.Opacity = 1;
            GenreCloudSurface.Opacity = 1;
            var snapshot = await GetGenreCloudViewSnapshotAsync(parentKey, cancellationToken);
            if (!CanPublish()) return;
            void Publish(GenreCloudViewSnapshot snapshot)
            {
                if (!CanPublish()) return;
                GenreCloudNodesCanvas.Children.Clear();
                GenreCloudBreadcrumbPanel.Children.Clear();
                foreach (var row in snapshot.TrackRows)
                {
                    if (row.OrynivoServer is not null && row.FilePath is string path)
                        _orynivoTracksByUrl[path] = row;
                }
                var nodes = snapshot.Nodes;
                _genreCloudNodes = nodes;
                BuildGenreCloudBreadcrumb(parentKey);
                BuildGenreCloudNodes(nodes, GenreAlbumRecommendationsRadioButton.IsChecked == true);
                GenreCloudNodesCanvas.Opacity = 1;
                GenreCloudEmptyTextBlock.IsVisible = nodes.Count == 0 && string.IsNullOrWhiteSpace(parentKey);
                GenreCloudLeafTextBlock.IsVisible = nodes.Count == 0 && !string.IsNullOrWhiteSpace(parentKey);
                GenreCloudLeafTextBlock.Text = GenreCloudLeafTextBlock.IsVisible
                    ? GetGenreCloudDisplayName(parentKey!)
                    : string.Empty;

                var rows = snapshot.TrackRows;
                var albumRows = snapshot.AlbumRows;
                _genreCloudTrackRows = rows;
                _genreCloudAlbumRows = albumRows;
                HideGenreCloudLoading(request);
                ApplyGenreRecommendationMode();
                var backgroundMode = _settings.GenreCloudBackground;
                var backgroundWidth = (int)Math.Clamp(
                    Math.Ceiling(Math.Max(GenreCloudSurface.Bounds.Width, 1000) / 250d) * 250,
                    1000,
                    4000);
                var backgroundColumns = Math.Clamp(backgroundWidth / 250, 4, 16);
                var backgroundImageCount = Math.Min(
                    backgroundColumns * 2,
                    GenreCloudBackgroundMaximumImages);
                _ = UpdateGenreCloudBackgroundAsync(
                    parentKey,
                    backgroundMode == GenreCloudBackgroundMode.Albums ? albumRows : rows,
                    backgroundMode,
                    backgroundWidth,
                    backgroundColumns,
                    backgroundImageCount,
                    cancellationToken,
                    CanPublish);
            }
            Publish(snapshot);
            if (hasCachedView && (isParentCurrent is not null || IsGenreCloudViewStale(parentKey)))
            {
                // Refresh behind the interactive cached level. Preserve its controls,
                // selection and scroll when the display data did not change.
                var fresh = await RefreshGenreCloudViewSnapshotAsync(parentKey, cancellationToken);
                if (!CanPublish()) return;
                if (GenreCloudDisplayFingerprint(snapshot) != GenreCloudDisplayFingerprint(fresh))
                {
                    var selected = GetSelectedContentRow();
                    var offset = CaptureCurrentVerticalOffset();
                    Publish(fresh);
                    var rows = GenreAlbumRecommendationsRadioButton.IsChecked == true
                        ? fresh.AlbumRows : fresh.TrackRows;
                    RestoreSelection(rows, selected?.Id, offset, selected?.SourceKey,
                        () => CanPublish() && ReferenceEquals(_genreCloudTrackRows, fresh.TrackRows));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Navigation or a newer drill-down superseded this request.
        }
        catch (Exception)
        {
            // Failed refreshes retain the previously rendered level.
        }
        finally { HideGenreCloudLoading(request); }
    }

    /// <summary>
    /// Returns a resolved Genre Cloud level from the session cache or coalesces an
    /// existing load for the same library generation and taxonomy key.
    /// </summary>
    /// <param name="parentKey">Selected taxonomy key, or <see langword="null"/> for the root.</param>
    /// <param name="cancellationToken">Token that cancels waiting when navigation changes.</param>
    /// <returns>The resolved nodes and recommendation rows for the requested level.</returns>
    private Task<GenreCloudViewSnapshot> GetGenreCloudViewSnapshotAsync(
        string? parentKey, CancellationToken cancellationToken) =>
        LoadCachedGenreCloudViewAsync(parentKey, cancellationToken, refresh: false);

    /// <summary>Revalidates a retained cloud level without clearing its visible content.</summary>
    /// <param name="parentKey">Selected taxonomy key.</param>
    /// <param name="cancellationToken">Foreground waiting cancellation.</param>
    /// <returns>The newly resolved level.</returns>
    private Task<GenreCloudViewSnapshot> RefreshGenreCloudViewSnapshotAsync(
        string? parentKey, CancellationToken cancellationToken) =>
        LoadCachedGenreCloudViewAsync(parentKey, cancellationToken, refresh: true);

    /// <summary>Shares generation-bound loads while retaining bounded stale snapshots.</summary>
    /// <param name="parentKey">Selected taxonomy key.</param>
    /// <param name="cancellationToken">Foreground waiting cancellation.</param>
    /// <param name="refresh">Whether to bypass the retained presentation.</param>
    /// <returns>Retained or freshly loaded data.</returns>
    private async Task<GenreCloudViewSnapshot> LoadCachedGenreCloudViewAsync(
        string? parentKey, CancellationToken cancellationToken, bool refresh)
    {
        var key = CreateGenreCloudViewCacheKey(parentKey);
        var generation = Volatile.Read(ref _genreCloudCatalogGeneration);
        var previewIdentity = ViewPreviewIdentity();
        var previewVersion = Volatile.Read(ref _previewConfigurationVersion);
        var loadKey = $"{generation};{key}";
        Task<GenreCloudViewSnapshot> loadTask;
        CompletedWorkProgress progress;
        lock (_genreCloudViewCacheSync)
        {
            if (!refresh && _genreCloudViewCache.TryGetValue(key, out var cached))
            {
                _genreCloudViewCache[key] = cached with { LastAccessUtc = DateTimeOffset.UtcNow };
                return cached.Snapshot;
            }
            if (!_genreCloudViewLoads.TryGetValue(loadKey, out loadTask!))
            {
                progress = new CompletedWorkProgress((_settings.OrynivoServers ?? []).Count + 5);
                _genreCloudLoadProgress[loadKey] = progress;
                var completion = new TaskCompletionSource<GenreCloudViewSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
                loadTask = completion.Task;
                _genreCloudViewLoads[loadKey] = loadTask;
                _ = CompleteAsync(completion);
            }
            else progress = _genreCloudLoadProgress[loadKey];
        }
        try { return await loadTask.WaitAsync(cancellationToken); }
        finally
        {
            if (loadTask.IsCompleted)
            {
                lock (_genreCloudViewCacheSync)
                    if (_genreCloudViewLoads.TryGetValue(loadKey, out var active) && ReferenceEquals(active, loadTask))
                    {
                        _genreCloudViewLoads.Remove(loadKey);
                        _genreCloudLoadProgress.Remove(loadKey);
                    }
            }
        }
        async Task CompleteAsync(TaskCompletionSource<GenreCloudViewSnapshot> completion)
        {
            try { completion.SetResult(await LoadAndCacheAsync()); }
            catch (Exception exception) { completion.SetException(exception); }
            finally
            {
                lock (_genreCloudViewCacheSync)
                    if (_genreCloudViewLoads.TryGetValue(loadKey, out var active) && ReferenceEquals(active, completion.Task))
                    {
                        _genreCloudViewLoads.Remove(loadKey);
                        _genreCloudLoadProgress.Remove(loadKey);
                    }
            }
        }
        async Task<GenreCloudViewSnapshot> LoadAndCacheAsync()
        {
            // Capture source adapters on the UI caller before yielding. Shared work
            // finishes/cache-publishes even when every foreground waiter leaves.
            var pending = LoadGenreCloudViewSnapshotAsync(parentKey, CancellationToken.None, progress);
            GenreCloudViewSnapshot result;
            var complete = true;
            try { result = await pending; }
            catch (Exception) when (!IsGenreCloudViewCached(parentKey))
            {
                // A first visit without a previous preview can still display the
                // available local library. Never persist that as a complete result.
                complete = false;
                result = await LoadLocalGenreCloudPreviewAsync(parentKey);
            }
            lock (_genreCloudViewCacheSync)
                if (complete && generation == Volatile.Read(ref _genreCloudCatalogGeneration) &&
                    key == CreateGenreCloudViewCacheKey(parentKey))
                {
                    _genreCloudViewCache[key] = new(result, DateTimeOffset.UtcNow, generation);
                    TrimGenreCloudViewCache();
                    SaveViewPreview(previewIdentity, "cloud;" + (parentKey ?? "<root>"),
                        new PreviewCloud(result.Nodes, SavePreviewRows(result.TrackRows), SavePreviewRows(result.AlbumRows)),
                        previewVersion);
                }
            return result;
        }
    }

    /// <summary>Provides usable local data when a cold cloud visit cannot load every source.</summary>
    /// <param name="parentKey">Requested taxonomy level.</param>
    /// <returns>A non-cacheable local-only presentation.</returns>
    private async Task<GenreCloudViewSnapshot> LoadLocalGenreCloudPreviewAsync(string? parentKey)
    {
        var local = await Task.Run(() =>
        {
            using var db = AudioDatabase.OpenDefault();
            return GenreCloudService.BuildSnapshot(db.GetTrackFacets(), parentKey, 100);
        });
        var rows = await ResolveGenreCandidateRowsAsync(local.Candidates
            .Select(candidate => new GenreCloudCandidate(null, candidate, 0)).ToList(),
            CancellationToken.None, registerRemoteMetadata: false);
        var albums = await ResolveGenreCandidateAlbumRowsAsync(rows, CancellationToken.None);
        return new(local.Nodes.ToList(), rows, albums);
    }

    /// <summary>Compares only transient cloud display/source data, never bitmap instances.</summary>
    /// <param name="snapshot">Resolved nodes and recommendation rows.</param>
    /// <returns>A non-persisted display digest.</returns>
    private static string GenreCloudDisplayFingerprint(GenreCloudViewSnapshot snapshot)
    {
        return ViewPreviewStore.Fingerprint(new
        {
            snapshot.Nodes,
            Tracks = SavePreviewRows(snapshot.TrackRows),
            Albums = SavePreviewRows(snapshot.AlbumRows)
        });
    }

    /// <summary>Checks whether the requested level can be rendered without source loading.</summary>
    /// <param name="parentKey">Selected taxonomy key, or <see langword="null"/> for the root.</param>
    /// <returns><see langword="true"/> when a current completed cache entry exists.</returns>
    private bool IsGenreCloudViewCached(string? parentKey)
    {
        var key = CreateGenreCloudViewCacheKey(parentKey);
        lock (_genreCloudViewCacheSync)
            return _genreCloudViewCache.ContainsKey(key);
    }

    /// <summary>Checks whether a retained level predates a catalog notification.</summary>
    /// <param name="parentKey">Selected taxonomy level.</param>
    /// <returns>Whether background revalidation is needed.</returns>
    private bool IsGenreCloudViewStale(string? parentKey)
    {
        var key = CreateGenreCloudViewCacheKey(parentKey);
        lock (_genreCloudViewCacheSync)
            return _genreCloudViewCache.TryGetValue(key, out var cached) &&
                cached.Generation != Volatile.Read(ref _genreCloudCatalogGeneration);
    }

    /// <summary>Loads one cacheable cloud level using copied server connections without playback publication.</summary>
    /// <param name="parentKey">Selected taxonomy key, or <see langword="null"/> for the root.</param>
    /// <param name="cancellationToken">Token that cancels source and row resolution.</param>
    /// <param name="progress">Shared completed-step counter for foreground feedback.</param>
    /// <returns>A complete cacheable view snapshot.</returns>
    private async Task<GenreCloudViewSnapshot> LoadGenreCloudViewSnapshotAsync(
        string? parentKey,
        CancellationToken cancellationToken,
        CompletedWorkProgress progress)
    {
        var servers = (_settings.OrynivoServers ?? []).Select(server => new OrynivoServerSettings
        {
            Id = server.Id,
            Name = server.Name,
            BaseUrl = server.BaseUrl,
            ApiKey = server.ApiKey,
            ProfileId = server.ProfileId,
            StreamingFormat = server.StreamingFormat,
            StreamingBitrateKbps = server.StreamingBitrateKbps
        }).ToArray();
        var localTask = progress.TrackAsync(LoadLocalSourceAsync());
        async Task<GenreCloudSource> LoadLocalSourceAsync()
        {
            var facets = await GetGenreCloudLocalFacetsAsync().WaitAsync(cancellationToken);
            return await Task.Run(() => new GenreCloudSource(null,
                GenreCloudService.BuildSnapshot(facets, parentKey, 500)), cancellationToken);
        }
        var listeningWeightsTask = progress.TrackAsync(Task.Run(LoadGenreListeningWeights, cancellationToken));
        var remoteTasks = servers
            .Select(server => progress.TrackAsync(LoadRemoteGenreCloudAsync(server, parentKey, cancellationToken)))
            .ToArray();

        await Task.WhenAll(remoteTasks.Append<Task>(localTask).Append(listeningWeightsTask));
        var sources = new List<GenreCloudSource> { await localTask };
        sources.AddRange(await Task.WhenAll(remoteTasks));
        var listeningWeights = await listeningWeightsTask;

        var composed = await Task.Run(() =>
        {
            var nodes = sources
                .SelectMany(source => source.Snapshot.Nodes)
                .GroupBy(node => node.Key, StringComparer.Ordinal)
                .Select(group => new GenreCloudNode(
                    group.Key,
                    group.First().DisplayName,
                    group.Sum(node => node.TrackCount),
                    group.Sum(node => node.AlbumCount),
                    group.Any(node => node.HasChildren)))
                .OrderByDescending(node => node.TrackCount)
                .ThenBy(node => node.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            var candidates = sources
                .SelectMany(source => source.Snapshot.Candidates.Select(candidate =>
                    new GenreCloudCandidate(
                        source.Server,
                        candidate,
                        CalculateGenreCandidateScore(source.Server, candidate, listeningWeights))))
                .OrderByDescending(candidate => candidate.Score)
                .Take(100)
                .ToList();
            return (Nodes: nodes, Candidates: candidates);
        }, cancellationToken);
        progress.CompleteStep();

        var rows = await ResolveGenreCandidateRowsAsync(composed.Candidates, cancellationToken, registerRemoteMetadata: false);
        progress.CompleteStep();
        var albumRows = await ResolveGenreCandidateAlbumRowsAsync(rows, cancellationToken);
        progress.CompleteStep();
        return new GenreCloudViewSnapshot(composed.Nodes, rows, albumRows);
    }

    /// <summary>Builds a credential-free session-cache identity for one taxonomy level.</summary>
    /// <param name="parentKey">Selected taxonomy key, or <see langword="null"/> for the root.</param>
    /// <returns>The current cache identity.</returns>
    private string CreateGenreCloudViewCacheKey(string? parentKey)
    {
        var servers = string.Join('|', (_settings.OrynivoServers ?? [])
            .OrderBy(server => server.Id, StringComparer.Ordinal)
            .Select(server => $"{server.Id}:{StringComparer.Ordinal.GetHashCode(server.BaseUrl ?? string.Empty)}"));
        return $"{parentKey ?? "<root>"};{servers}";
    }

    /// <summary>Evicts least-recently-used Genre Cloud levels beyond the session bound.</summary>
    private void TrimGenreCloudViewCache()
    {
        while (_genreCloudViewCache.Count > GenreCloudViewCacheMaximumEntries)
        {
            var oldestKey = _genreCloudViewCache
                .MinBy(pair => pair.Value.LastAccessUtc).Key;
            _genreCloudViewCache.Remove(oldestKey);
        }
    }

    /// <summary>Shares local classification input until catalog or profile invalidation.</summary>
    /// <returns>The current generation's compact local track facets.</returns>
    private Task<List<TrackFacetInfo>> GetGenreCloudLocalFacetsAsync()
    {
        lock (_genreCloudViewCacheSync)
        {
            if (_genreCloudLocalFacets is null || _genreCloudLocalFacets.IsFaulted || _genreCloudLocalFacets.IsCanceled)
                _genreCloudLocalFacets = Task.Run(() =>
                {
                    using var db = AudioDatabase.OpenDefault();
                    return db.GetTrackFacets();
                });
            return _genreCloudLocalFacets;
        }
    }

    /// <summary>Rejects pending cloud loads while retaining the last completed presentation.</summary>
    private void InvalidateGenreCloudViewCache()
    {
        Interlocked.Increment(ref _genreCloudCatalogGeneration);
        lock (_genreCloudViewCacheSync)
        {
            _genreCloudLocalFacets = null;
            _genreCloudViewLoads.Clear();
            _genreCloudLoadProgress.Clear();
        }
    }

    /// <summary>Loads or creates the muted artist collage for the selected genre level.</summary>
    /// <param name="genreKey">Selected taxonomy key, or <see langword="null"/> for the root.</param>
    /// <param name="rows">Ranked track recommendations from which artist identities are selected.</param>
    /// <param name="mode">Configured background artwork source.</param>
    /// <param name="renderWidth">Width of the cached mosaic in pixels.</param>
    /// <param name="columnCount">Maximum tile columns appropriate for the current surface width.</param>
    /// <param name="imageCount">Maximum number of unique images to render.</param>
    /// <param name="cancellationToken">Token that cancels stale genre navigation.</param>
    /// <param name="isCurrent">Guard for the owning foreground cloud request.</param>
    /// <returns>A task completing after background publication or abandonment.</returns>
    private async Task UpdateGenreCloudBackgroundAsync(
        string? genreKey,
        IReadOnlyList<ContentRow> rows,
        GenreCloudBackgroundMode mode,
        int renderWidth,
        int columnCount,
        int imageCount,
        CancellationToken cancellationToken,
        Func<bool> isCurrent)
    {
        try
        {
            await UpdateGenreCloudBackgroundCoreAsync(
                genreKey,
                rows,
                mode,
                renderWidth,
                columnCount,
                imageCount,
                cancellationToken,
                isCurrent);
        }
        catch (OperationCanceledException)
        {
            // Navigation to another genre invalidated this background.
        }
        catch
        {
            // Decorative artwork must never prevent genre navigation or recommendations.
        }
    }

    /// <summary>Performs cache lookup, image resolution, rendering, and guarded UI assignment.</summary>
    /// <param name="genreKey">Selected taxonomy key, or <see langword="null"/> for the root.</param>
    /// <param name="rows">Ranked track recommendations from which artist identities are selected.</param>
    /// <param name="mode">Configured background artwork source.</param>
    /// <param name="renderWidth">Width of the cached mosaic in pixels.</param>
    /// <param name="columnCount">Maximum tile columns appropriate for the current surface width.</param>
    /// <param name="imageCount">Maximum number of unique images to render.</param>
    /// <param name="cancellationToken">Token that cancels stale genre navigation.</param>
    /// <param name="isCurrent">Guard for the owning foreground cloud request.</param>
    /// <returns>A task completing after background publication or abandonment.</returns>
    private async Task UpdateGenreCloudBackgroundCoreAsync(
        string? genreKey,
        IReadOnlyList<ContentRow> rows,
        GenreCloudBackgroundMode mode,
        int renderWidth,
        int columnCount,
        int imageCount,
        CancellationToken cancellationToken,
        Func<bool> isCurrent)
    {
        bool CanPublish() => isCurrent() && _settings.GenreCloudBackground == mode;
        if (mode == GenreCloudBackgroundMode.None || !CanPublish())
            return;

        var cachePath = GetGenreCloudBackgroundCachePath(genreKey, mode, columnCount);
        if (!IsFreshGenreCloudBackground(cachePath))
        {
            var imageSources = mode == GenreCloudBackgroundMode.Albums
                ? ResolveGenreCloudAlbumImages(rows, imageCount * 3)
                : await ResolveGenreCloudArtistImagesAsync(rows, imageCount * 3, cancellationToken);
            if (!CanPublish()) return;
            var imageData = await LoadGenreCloudImageDataAsync(
                imageSources,
                imageCount,
                cancellationToken);
            if (!CanPublish()) return;
            if (imageData.Count > 0)
            {
                await Task.Run(
                    () => RenderGenreCloudBackground(
                        cachePath,
                        imageData,
                        renderWidth,
                        columnCount),
                    cancellationToken);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!CanPublish() || !File.Exists(cachePath))
            return;

        var image = await Task.Run(() => CreateArtworkImage(cachePath, renderWidth), cancellationToken);
        if (image is null) return;
        if (cancellationToken.IsCancellationRequested || !CanPublish())
        {
            (image as IDisposable)?.Dispose();
            return;
        }

        GenreCloudBackgroundImage.Source = image;
        GenreCloudBackgroundImage.Opacity = _settings.GenreCloudBackgroundOpacity;
        GenreCloudBackgroundShade.Opacity = 0.52;
    }

    /// <summary>Resolves cached local and remote artist images in recommendation order.</summary>
    /// <param name="rows">Ranked genre recommendation rows.</param>
    /// <param name="sourceLimit">Maximum number of candidate image locations to return.</param>
    /// <param name="cancellationToken">Token that cancels remote catalog requests.</param>
    /// <returns>At most sixteen distinct artist image locations.</returns>
    private async Task<List<GenreCloudBackgroundImageSource>> ResolveGenreCloudArtistImagesAsync(
        IReadOnlyList<ContentRow> rows,
        int sourceLimit,
        CancellationToken cancellationToken)
    {
        var localIds = rows
            .Where(row => row.OrynivoServer is null && row.ArtistId is not null)
            .Select(row => row.ArtistId!.Value)
            .Distinct()
            .ToArray();
        var localImages = await Task.Run(() =>
        {
            using var db = AudioDatabase.OpenDefault();
            return localIds
                .Select(id => (Id: id, Path: db.GetArtistById(id)?.ImagePath))
                .Where(item => !string.IsNullOrWhiteSpace(item.Path) && File.Exists(item.Path))
                .ToDictionary(item => item.Id, item => item.Path!);
        }, cancellationToken);

        var remoteImages = new Dictionary<string, Dictionary<long, string>>(StringComparer.Ordinal);
        foreach (var server in rows
                     .Where(row => row.OrynivoServer is not null && row.ArtistId is not null)
                     .Select(row => row.OrynivoServer!)
                     .DistinctBy(server => server.Id))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var artists = await _orynivoClient.GetArtistsAsync(server, cancellationToken);
                remoteImages[server.Id] = artists
                    .Where(artist => artist.HasImage)
                    .ToDictionary(
                        artist => artist.Id,
                        artist => OrynivoServerClient.GetArtistArtworkUrl(server, artist.Id));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                remoteImages[server.Id] = [];
            }
        }

        var result = new List<GenreCloudBackgroundImageSource>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row.ArtistId is not long artistId)
                continue;

            var identity = row.OrynivoServer is null
                ? $"local:{artistId}"
                : $"server:{row.OrynivoServer.Id}:{artistId}";
            if (!seen.Add(identity))
                continue;

            string? location = null;
            if (row.OrynivoServer is null)
                localImages.TryGetValue(artistId, out location);
            else if (remoteImages.TryGetValue(row.OrynivoServer.Id, out var serverImages))
                serverImages.TryGetValue(artistId, out location);

            if (!string.IsNullOrWhiteSpace(location))
                result.Add(new GenreCloudBackgroundImageSource(row.OrynivoServer is not null, location));
            if (result.Count >= sourceLimit)
                break;
        }

        return result;
    }

    /// <summary>Resolves distinct recommendation album covers in rank order.</summary>
    /// <param name="rows">Ranked genre recommendation rows.</param>
    /// <param name="sourceLimit">Maximum number of candidate image locations to return.</param>
    /// <returns>At most sixteen local or remote cover image locations.</returns>
    private static List<GenreCloudBackgroundImageSource> ResolveGenreCloudAlbumImages(
        IReadOnlyList<ContentRow> rows,
        int sourceLimit)
    {
        var result = new List<GenreCloudBackgroundImageSource>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var location = !string.IsNullOrWhiteSpace(row.ArtworkPath)
                ? row.ArtworkPath
                : row.ThumbnailPath;
            if (string.IsNullOrWhiteSpace(location))
                continue;

            var identity = row.OrynivoServer is null
                ? $"local:{row.AlbumId}:{location}"
                : $"server:{row.OrynivoServer.Id}:{row.AlbumId}";
            if (!seen.Add(identity))
                continue;
            if (!IsHttpUrl(location) && !File.Exists(location))
                continue;

            result.Add(new GenreCloudBackgroundImageSource(IsHttpUrl(location), location));
            if (result.Count >= sourceLimit)
                break;
        }

        return result;
    }

    /// <summary>Reads artist image bytes without persisting authenticated remote URLs.</summary>
    /// <param name="images">Resolved local paths or in-memory remote artwork URLs.</param>
    /// <param name="imageLimit">Maximum number of content-distinct image payloads to return.</param>
    /// <param name="cancellationToken">Token that cancels file and network reads.</param>
    /// <returns>Decodable image payloads in recommendation order.</returns>
    private static async Task<List<byte[]>> LoadGenreCloudImageDataAsync(
        IReadOnlyList<GenreCloudBackgroundImageSource> images,
        int imageLimit,
        CancellationToken cancellationToken)
    {
        var result = new List<byte[]>();
        var contentFingerprints = new HashSet<ulong>();
        foreach (var image in images)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                byte[] data;
                if (!image.IsRemote)
                {
                    data = await File.ReadAllBytesAsync(image.Location, cancellationToken);
                }
                else
                {
                    var cachedPath = GetRemoteArtworkCachePath(image.Location, 320);
                    if (File.Exists(cachedPath))
                        data = await File.ReadAllBytesAsync(cachedPath, cancellationToken);
                    else
                    {
                        data = await RemoteArtworkHttpClient.GetByteArrayAsync(image.Location, cancellationToken);
                        WriteRemoteArtworkCache(image.Location, data);
                    }
                }

                if (data.Length is > 0 and <= 16 * 1024 * 1024 &&
                    TryCreateGenreCloudImageFingerprint(data, out var fingerprint) &&
                    contentFingerprints.Add(fingerprint))
                {
                    result.Add(data);
                    if (result.Count >= imageLimit)
                        break;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // A missing artist image must not prevent the remaining collage from loading.
            }
        }

        return result;
    }

    /// <summary>Creates a compact perceptual fingerprint so differently encoded copies are not tiled twice.</summary>
    /// <param name="imageData">Encoded source image.</param>
    /// <param name="fingerprint">Receives the 8×8 average-luminance hash.</param>
    /// <returns><see langword="true"/> when the image could be decoded.</returns>
    private static bool TryCreateGenreCloudImageFingerprint(
        byte[] imageData,
        out ulong fingerprint)
    {
        fingerprint = 0;
        using var source = SKBitmap.Decode(imageData);
        if (source is null || source.Width <= 0 || source.Height <= 0)
            return false;
        using var thumbnail = source.Resize(
            new SKImageInfo(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        if (thumbnail is null)
            return false;

        Span<float> luminance = stackalloc float[GenreCloudImageFingerprint.SampleCount];
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                var color = thumbnail.GetPixel(x, y);
                luminance[y * 8 + x] = 0.2126f * color.Red + 0.7152f * color.Green + 0.0722f * color.Blue;
            }
        }

        fingerprint = GenreCloudImageFingerprint.Compute(luminance);
        return true;
    }

    /// <summary>Renders a grayscale, proportionally fitted tile collage into the genre cache.</summary>
    /// <param name="cachePath">Destination JPEG path.</param>
    /// <param name="imageData">Source image payloads.</param>
    /// <param name="renderWidth">Output mosaic width in pixels.</param>
    /// <param name="maximumColumns">Maximum number of columns for the current surface width.</param>
    private static void RenderGenreCloudBackground(
        string cachePath,
        IReadOnlyList<byte[]> imageData,
        int renderWidth,
        int maximumColumns)
    {
        var bitmaps = imageData
            .Select(SKBitmap.Decode)
            .Where(bitmap => bitmap is not null && bitmap.Width > 0 && bitmap.Height > 0)
            .Cast<SKBitmap>()
            .ToList();
        if (bitmaps.Count == 0)
            return;

        var temporaryPath = cachePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            using var surface = new SKBitmap(
                renderWidth,
                GenreCloudBackgroundHeight,
                SKColorType.Bgra8888,
                SKAlphaType.Premul);
            using var canvas = new SKCanvas(surface);
            canvas.Clear(new SKColor(10, 20, 34));
            using var paint = new SKPaint
            {
                IsAntialias = true,
                ColorFilter = SKColorFilter.CreateColorMatrix(
                [
                    0.2126f, 0.7152f, 0.0722f, 0, 0,
                    0.2126f, 0.7152f, 0.0722f, 0, 0,
                    0.2126f, 0.7152f, 0.0722f, 0, 0,
                    0,       0,       0,       1, 0
                ])
            };

            var rowCount = bitmaps.Count > maximumColumns ? 2 : 1;
            var columnCount = (int)Math.Ceiling(bitmaps.Count / (double)rowCount);
            var tileWidth = renderWidth / (float)columnCount;
            var tileHeight = GenreCloudBackgroundHeight / (float)rowCount;
            var verticalOffset = (GenreCloudBackgroundHeight - rowCount * tileHeight) / 2f;
            for (var index = 0; index < bitmaps.Count; index++)
            {
                var bitmap = bitmaps[index];
                var row = index / columnCount;
                var firstIndexInRow = row * columnCount;
                var itemsInRow = Math.Min(columnCount, bitmaps.Count - firstIndexInRow);
                var column = index - firstIndexInRow;
                var horizontalOffset = (renderWidth - itemsInRow * tileWidth) / 2f;
                var destination = new SKRect(
                    horizontalOffset + column * tileWidth,
                    verticalOffset + row * tileHeight,
                    horizontalOffset + (column + 1) * tileWidth,
                    verticalOffset + (row + 1) * tileHeight);
                var scale = Math.Min(tileWidth / bitmap.Width, tileHeight / bitmap.Height);
                var fittedWidth = bitmap.Width * scale;
                var fittedHeight = bitmap.Height * scale;
                var fittedDestination = new SKRect(
                    destination.MidX - fittedWidth / 2f,
                    destination.MidY - fittedHeight / 2f,
                    destination.MidX + fittedWidth / 2f,
                    destination.MidY + fittedHeight / 2f);

                // SkiaSharp 3 moved the sampling quality from SKPaint to the draw
                // call, which for a scaled bitmap is DrawImage with SKSamplingOptions.
                using var tileImage = SKImage.FromBitmap(bitmap);
                canvas.DrawImage(
                    tileImage,
                    new SKRect(0, 0, bitmap.Width, bitmap.Height),
                    fittedDestination,
                    new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
                    paint);
            }

            using var image = SKImage.FromBitmap(surface);
            using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 82);
            using (var stream = File.Create(temporaryPath))
                encoded.SaveTo(stream);
            File.Move(temporaryPath, cachePath, true);
        }
        finally
        {
            foreach (var bitmap in bitmaps)
                bitmap.Dispose();
            try { File.Delete(temporaryPath); }
            catch { }
        }
    }

    /// <summary>Returns the non-sensitive cache path for one genre taxonomy level.</summary>
    /// <param name="genreKey">Taxonomy key, or <see langword="null"/> for the root.</param>
    /// <param name="mode">Artwork source represented by the cached mosaic.</param>
    /// <param name="columnCount">Width-derived tile column count represented by the cache.</param>
    /// <returns>Absolute JPEG cache path.</returns>
    private static string GetGenreCloudBackgroundCachePath(
        string? genreKey,
        GenreCloudBackgroundMode mode,
        int columnCount)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"v6|{mode}|{columnCount}|{genreKey ?? "root"}")));
        return AppPaths.GetDataPath("genre-cloud-backgrounds", $"{key}.jpg");
    }

    /// <summary>Checks whether a cached collage can be reused.</summary>
    /// <param name="cachePath">Absolute collage path.</param>
    /// <returns><see langword="true"/> when the collage is no older than one day.</returns>
    private static bool IsFreshGenreCloudBackground(string cachePath)
        => File.Exists(cachePath) &&
           DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath) <= GenreCloudBackgroundLifetime;

    /// <summary>Collapses the Genre Cloud surfaces before an album detail view is displayed.</summary>
    private void HideGenreCloudForDetailView()
    {
        GenreCloudPanel.IsVisible = false;
        GenreCloudSurface.IsVisible = false;
    }

    /// <summary>Loads a compact genre snapshot from one server, with a facet fallback for older servers.</summary>
    private async Task<GenreCloudSource> LoadRemoteGenreCloudAsync(
        OrynivoServerSettings server,
        string? parentKey,
        CancellationToken cancellationToken)
    {
        var snapshot = await _orynivoClient.GetGenreCloudAsync(
            server,
            parentKey,
            500,
            cancellationToken: cancellationToken);
        var returnedWrongLevel = !string.Equals(
            snapshot.ParentKey,
            parentKey,
            StringComparison.Ordinal);
        if (returnedWrongLevel || snapshot.Nodes.Count == 0 && snapshot.Candidates.Count == 0)
        {
            var facets = await _orynivoClient.GetTrackFacetsAsync(server, cancellationToken, requireComplete: true);
            snapshot = GenreCloudService.BuildSnapshot(facets, parentKey, 500);
        }
        return new GenreCloudSource(server, snapshot);
    }

    /// <summary>Returns taxonomy weights derived from listening time across all recorded playback sources.</summary>
    private static IReadOnlyDictionary<string, double> LoadGenreListeningWeights()
    {
        using var db = AudioDatabase.OpenDefault();
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (genre, seconds) in db.GetTopGenres(100))
        {
            foreach (var key in GenreCloudService.ResolveGenreKeys(genre))
                result[key] = result.GetValueOrDefault(key) + seconds;
        }
        return result;
    }

    /// <summary>Combines listening affinity, favorite state, and stable variation into a recommendation score.</summary>
    private double CalculateGenreCandidateScore(
        OrynivoServerSettings? server,
        GenreCloudTrackCandidate candidate,
        IReadOnlyDictionary<string, double> listeningWeights)
    {
        var isFavorite = server is null
            ? candidate.IsFavorite
            : IsOrynivoFavorite(server, "Track", candidate.TrackId);
        return GenreRecommendationScore.Compute(
            server?.Id,
            candidate.TrackId,
            candidate.GenreKey,
            isFavorite,
            listeningWeights);
    }

    /// <summary>Resolves candidates while guarding metadata publication.</summary>
    /// <param name="candidates">Ordered source-aware candidates.</param>
    /// <param name="cancellationToken">Owning cancellation.</param>
    /// <param name="isCurrent">Optional dispatcher-owned publication guard.</param>
    /// <param name="registerRemoteMetadata">Whether admitted rows may enter the playback lookup.</param>
    /// <returns>Current playable rows.</returns>
    private async Task<List<ContentRow>> ResolveGenreCandidateRowsAsync(
        IReadOnlyList<GenreCloudCandidate> candidates,
        CancellationToken cancellationToken, Func<bool>? isCurrent = null, bool registerRemoteMetadata = true)
    {
        isCurrent ??= () => true;
        var resolved = new Dictionary<(string Source, long Id), ContentRow>();
        var localIds = candidates.Where(candidate => candidate.Server is null)
            .Select(candidate => candidate.Track.TrackId).Distinct().ToList();
        if (localIds.Count > 0)
        {
            var localTracks = await Task.Run(() =>
            {
                using var db = AudioDatabase.OpenDefault();
                return db.GetTrackListByIds(localIds);
            }, cancellationToken);
            if (!isCurrent()) return [];
            foreach (var track in localTracks)
                resolved[("local", track.Id)] = ToTrackContentRow(track);
        }

        var remoteGroups = candidates.Where(candidate => candidate.Server is not null)
            .GroupBy(candidate => candidate.Server!.Id, StringComparer.Ordinal);
        var remoteResults = await Task.WhenAll(remoteGroups.Select(async group =>
        {
            var server = group.First().Server!;
            var ids = group.Select(candidate => candidate.Track.TrackId).Distinct().ToList();
            var tracks = await _orynivoClient.GetTracksByIdsAsync(server, ids, cancellationToken,
                requireComplete: !registerRemoteMetadata);
            return (Server: server, Tracks: tracks);
        }));
        cancellationToken.ThrowIfCancellationRequested();
        if (!isCurrent()) return [];
        foreach (var source in remoteResults)
            foreach (var track in source.Tracks)
                resolved[($"server:{source.Server.Id}", track.Id)] = ToOrynivoTrackContentRow(source.Server, track, registerRemoteMetadata);

        return candidates
            .Select(candidate => resolved.GetValueOrDefault((
                candidate.Server is null ? "local" : $"server:{candidate.Server.Id}",
                candidate.Track.TrackId)))
            .Where(row => row is not null)
            .Cast<ContentRow>()
            .DistinctBy(row => (row.OrynivoServer?.Id ?? "local", row.Id))
            .ToList();
    }

    /// <summary>Resolves the distinct albums represented by the ranked track recommendations.</summary>
    /// <param name="trackRows">Source-aware ranked tracks.</param>
    /// <param name="cancellationToken">Owning recommendation cancellation.</param>
    /// <returns>Available local and remote albums without discarding successful sources.</returns>
    private async Task<List<ContentRow>> ResolveGenreCandidateAlbumRowsAsync(
        IReadOnlyList<ContentRow> trackRows,
        CancellationToken cancellationToken)
    {
        var localAlbumIds = trackRows
            .Where(row => row.OrynivoServer is null && row.AlbumId.HasValue)
            .Select(row => row.AlbumId!.Value).Distinct().ToList();
        var localTask = Task.Run(() =>
        {
            using var db = AudioDatabase.OpenDefault();
            return db.GetAlbumsByIds(localAlbumIds).Select(album => new LibraryCatalogAlbum(
                LibraryCatalogSource.Local, album.Id, album.Album, album.DisplayArtist,
                album.Year, album.ArtworkPath, album.ThumbnailPath, album.IsFavorite, album.ArtistId)).ToList();
        }, cancellationToken);
        var remoteTasks = trackRows
            .Where(row => row.OrynivoServer is not null && row.AlbumId.HasValue)
            .GroupBy(row => row.OrynivoServer!.Id, StringComparer.Ordinal)
            .Select(async group =>
            {
                var server = group.First().OrynivoServer!;
                var ids = group.Select(row => row.AlbumId!.Value).Distinct().ToList();
                var albums = await _orynivoClient.GetAlbumsByIdsAsync(server, ids, cancellationToken);
                return (Server: server, Albums: albums);
            }).ToArray();
        await Task.WhenAll(remoteTasks.Append<Task>(localTask));
        cancellationToken.ThrowIfCancellationRequested();
        var result = (await localTask).Select(album => ToCatalogAlbumContentRow(album)).ToList();
        foreach (var source in await Task.WhenAll(remoteTasks))
            result.AddRange(source.Albums.Select(album => ToCatalogAlbumContentRow(new LibraryCatalogAlbum(
                LibraryCatalogSource.OrynivoServer, album.Id, album.Album, album.DisplayArtist, album.Year,
                string.IsNullOrWhiteSpace(album.ArtworkPath) ? null : OrynivoServerClient.GetAlbumArtworkUrl(source.Server, album.Id, 320),
                string.IsNullOrWhiteSpace(album.ThumbnailPath) ? null : OrynivoServerClient.GetAlbumArtworkUrl(source.Server, album.Id, 96),
                IsOrynivoFavorite(source.Server, "Album", album.Id), album.ArtistId), source.Server)));

        var rank = trackRows
            .Where(row => row.AlbumId.HasValue)
            .Select((row, index) => new
            {
                Key = (row.OrynivoServer?.Id ?? "local", row.AlbumId!.Value),
                Index = index
            })
            .GroupBy(item => item.Key)
            .ToDictionary(group => group.Key, group => group.Min(item => item.Index));
        return result
            .Where(row => IsKnownAlbumTitle(row.Title))
            .DistinctBy(row => (row.OrynivoServer?.Id ?? "local", row.AlbumId ?? row.Id ?? 0))
            .OrderBy(row => rank.GetValueOrDefault((
                row.OrynivoServer?.Id ?? "local",
                row.AlbumId ?? row.Id ?? 0), int.MaxValue))
            .Take(40)
            .ToList();
    }

    /// <summary>Switches the recommendation result between playable tracks and album artwork cards.</summary>
    private void ApplyGenreRecommendationMode()
    {
        if (_currentTopLevelTag != "GenreCloud")
            return;
        var showAlbums = GenreAlbumRecommendationsRadioButton.IsChecked == true;
        ContentDataGrid.IsVisible = !showAlbums;
        AlbumArtworkListBox.IsVisible = showAlbums;
        ArtistArtworkListBox.IsVisible = false;
        if (showAlbums)
        {
            BindArtworkRows("Albums", _genreCloudAlbumRows);
            ContentCountTextBlock.Text = LocalizationManager.FormatEntryCount(_genreCloudAlbumRows.Count);
        }
        else
        {
            ContentDataGrid.ItemsSource = _genreCloudTrackRows;
            AlbumArtworkListBox.ItemsSource = null;
            ContentCountTextBlock.Text = LocalizationManager.FormatTrackCount(_genreCloudTrackRows.Count);
        }
    }

    /// <summary>Transfers foreground ownership after an explicit recommendation-mode click, reusing shared snapshot work.</summary>
    /// <param name="sender">Clicked recommendation-mode radio button.</param>
    /// <param name="e">Routed click event.</param>
    private async void GenreRecommendationMode_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not RadioButton radioButton || !_navigationRestores.TryAdmitNavigation())
            return;
        var showAlbums = ReferenceEquals(radioButton, GenreAlbumRecommendationsRadioButton);
        GenreAlbumRecommendationsRadioButton.IsChecked = showAlbums;
        GenreTrackRecommendationsRadioButton.IsChecked = !showAlbums;
        BuildGenreCloudNodes(_genreCloudNodes, showAlbums);
        ApplyGenreRecommendationMode();
        await ShowGenreCloudAsync(_genreCloudSelectedKey);
    }

    /// <summary>Builds clickable breadcrumbs from the selected taxonomy path.</summary>
    private void BuildGenreCloudBreadcrumb(string? parentKey)
    {
        AddGenreBreadcrumbButton(LocalizationManager.Current.AllGenres, null);
        if (string.IsNullOrWhiteSpace(parentKey))
            return;
        var path = GenreCloudService.BuildSnapshot([], parentKey).BreadcrumbKeys;
        foreach (var key in path)
            AddGenreBreadcrumbButton(GetGenreCloudDisplayName(key), key);
    }

    /// <summary>Adds one clickable genre breadcrumb.</summary>
    private void AddGenreBreadcrumbButton(string label, string? key)
    {
        var button = new Button
        {
            Content = label,
            Tag = key,
            Margin = new Thickness(0, 0, 7, 4),
            Padding = new Thickness(10, 5),
            FontSize = GetTypographySize("FontSizeCaption", 12)
        };
        button.Click += GenreCloudButton_OnClick;
        GenreCloudBreadcrumbPanel.Children.Add(button);
    }

    /// <summary>Builds count-scaled buttons whose deferred layout belongs to this binding.</summary>
    /// <param name="nodes">Taxonomy nodes to render.</param>
    /// <param name="useAlbumCounts">Whether to display album counts instead of track counts.</param>
    private void BuildGenreCloudNodes(IReadOnlyList<GenreCloudNode> nodes, bool useAlbumCounts)
    {
        var bindingVersion = ++_genreCloudNodeBindingVersion;
        var token = _genreCloudCts?.Token ?? CancellationToken.None;
        var parentKey = _genreCloudSelectedKey;
        var cacheKey = CreateGenreCloudViewCacheKey(parentKey);
        var navigationTag = _currentTopLevelTag;
        var bindingGeneration = Volatile.Read(ref _genreCloudCatalogGeneration);
        var restoreContext = _navigationRestores.Context;
        bool CanArrange() => bindingVersion == _genreCloudNodeBindingVersion &&
            bindingGeneration == Volatile.Read(ref _genreCloudCatalogGeneration) &&
            !token.IsCancellationRequested && GenreCloudPanel.IsVisible &&
            string.Equals(_currentTopLevelTag, navigationTag, StringComparison.Ordinal) &&
            string.Equals(_genreCloudSelectedKey, parentKey, StringComparison.Ordinal) &&
            string.Equals(CreateGenreCloudViewCacheKey(parentKey), cacheKey, StringComparison.Ordinal) &&
            (restoreContext is null || _navigationRestores.IsCurrent(restoreContext));

        GenreCloudNodesCanvas.Children.Clear();
        var maximum = Math.Max(1, nodes.Select(node => useAlbumCounts ? node.AlbumCount : node.TrackCount)
            .DefaultIfEmpty(1).Max());
        var minimumSize = GetTypographySize("FontSizeBody", 13);
        var maximumSize = GetTypographySize("FontSizeHeadline", 28);
        foreach (var node in nodes)
        {
            var count = useAlbumCounts ? node.AlbumCount : node.TrackCount;
            var scale = Math.Log(1 + count) / Math.Log(1 + maximum);
            var button = new Button
            {
                Content = $"{GetGenreCloudDisplayName(node.Key)}  ·  {count:N0}",
                Tag = node.Key,
                Margin = new Thickness(0, 0, 9, 9),
                Padding = new Thickness(12, 7),
                FontSize = minimumSize + (maximumSize - minimumSize) * scale,
                FontWeight = count == maximum ? FontWeight.SemiBold : FontWeight.Normal,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            button.Opacity = 0;
            button.Transitions = MotionPreferences.ResolveTransitions(
                _settings.ReduceMotion,
                new Transitions
                {
                    new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }
                });
            var scaleTransform = new ScaleTransform(0.82, 0.82);
            scaleTransform.Transitions = MotionPreferences.ResolveTransitions(
                _settings.ReduceMotion,
                new Transitions
                {
                    new DoubleTransition { Property = ScaleTransform.ScaleXProperty, Duration = TimeSpan.FromMilliseconds(260) },
                    new DoubleTransition { Property = ScaleTransform.ScaleYProperty, Duration = TimeSpan.FromMilliseconds(260) }
                });
            button.RenderTransform = scaleTransform;
            button.RenderTransformOrigin = RelativePoint.Center;
            button.Click += GenreCloudButton_OnClick;
            GenreCloudNodesCanvas.Children.Add(button);
        }

        Dispatcher.UIThread.Post(() => ArrangeGenreCloudNodes(CanArrange), DispatcherPriority.Loaded);
    }

    /// <summary>Places genre buttons in centered, collision-free cloud rows and starts their staggered transition.</summary>
    /// <param name="isCurrent">Checks the binding, catalog, navigation and restore ownership.</param>
    private void ArrangeGenreCloudNodes(Func<bool> isCurrent)
    {
        if (!isCurrent())
            return;
        const double horizontalGap = 14;
        const double verticalGap = 12;
        var width = Math.Max(320, GenreCloudSurface.Bounds.Width - 40);
        var maximumRowWidth = Math.Max(280, width - 24);
        var entries = new List<(Button Button, double Width, double Height, int Index)>();
        for (var index = 0; index < GenreCloudNodesCanvas.Children.Count; index++)
        {
            if (GenreCloudNodesCanvas.Children[index] is not Button button)
                continue;
            button.Measure(new Size(maximumRowWidth, double.PositiveInfinity));
            entries.Add((
                button,
                Math.Min(maximumRowWidth, Math.Max(90, button.DesiredSize.Width)),
                Math.Max(34, button.DesiredSize.Height),
                index));
        }

        var rows = new List<List<(Button Button, double Width, double Height, int Index)>>();
        var rowWidths = new List<double>();
        foreach (var entry in entries)
        {
            if (rows.Count == 0 || rowWidths[^1] + horizontalGap + entry.Width > maximumRowWidth)
            {
                rows.Add([]);
                rowWidths.Add(0);
            }
            var rowIndex = rows.Count - 1;
            rows[rowIndex].Add(entry);
            rowWidths[rowIndex] += (rows[rowIndex].Count > 1 ? horizontalGap : 0) + entry.Width;
        }

        var rowHeights = rows.Select(row => row.Max(entry => entry.Height)).ToList();
        var contentHeight = rowHeights.Sum() + Math.Max(0, rows.Count - 1) * verticalGap + 16;
        GenreCloudNodesCanvas.Height = Math.Max(330, contentHeight);
        var top = Math.Max(8, (GenreCloudNodesCanvas.Height - contentHeight) / 2 + 8);
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var left = Math.Max(8, (width - rowWidths[rowIndex]) / 2);
            foreach (var entry in rows[rowIndex])
            {
                Canvas.SetLeft(entry.Button, left);
                Canvas.SetTop(entry.Button, top + (rowHeights[rowIndex] - entry.Height) / 2);
                left += entry.Width + horizontalGap;
                var delay = TimeSpan.FromMilliseconds(Math.Min(entry.Index, 14) * 28);
                DispatcherTimer.RunOnce(() =>
                {
                    if (!isCurrent() || !GenreCloudNodesCanvas.Children.Contains(entry.Button))
                        return;
                    entry.Button.Opacity = 1;
                    if (entry.Button.RenderTransform is ScaleTransform transform)
                    {
                        transform.ScaleX = 1;
                        transform.ScaleY = 1;
                    }
                }, delay);
            }
            top += rowHeights[rowIndex] + verticalGap;
        }
    }

    /// <summary>Returns a numeric typography token for dynamic count-based scaling.</summary>
    private double GetTypographySize(string resourceKey, double fallback) =>
        this.TryFindResource(resourceKey, out var value) && value is double size ? size : fallback;

    /// <summary>Returns a localized UI name for virtual nodes and the taxonomy fallback for actual genres.</summary>
    private static string GetGenreCloudDisplayName(string key) => key == "more-genres"
        ? LocalizationManager.Current.MoreGenres
        : GenreCloudService.GetDisplayName(key);

    /// <summary>Handles cloud and breadcrumb drill-down actions.</summary>
    private async void GenreCloudButton_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button button)
            await ShowGenreCloudAsync(button.Tag as string);
    }
}
