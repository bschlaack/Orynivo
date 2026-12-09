using System.Net;
using System.Net.Http;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Orynivo;

namespace Orynivo.Library;

/// <summary>Downloaded artist biography and optional image from Wikipedia, Last.fm, or Fanart.tv.</summary>
/// <param name="Biography">Extracted biography text.</param>
/// <param name="ImagePath">Absolute path to the downloaded artist image, or <see langword="null"/>.</param>
/// <param name="SourceUrl">Canonical URL of the source page.</param>
/// <param name="Language">BCP 47 language code of the content, e.g. <c>en</c>, <c>de</c>.</param>
public sealed record ArtistProfileDownload(
    string Biography,
    string? ImagePath,
    string SourceUrl,
    string Language);

/// <summary>
/// Downloads artist biographies and images from Wikipedia or Last.fm.
/// Falls back to Wikipedia when Last.fm returns no result.
/// Throttles requests to avoid rate-limit errors and treats temporary transport
/// failures as retryable instead of as a definitive empty result.
/// </summary>
public static class ArtistProfileService
{
    private const long MaximumImageBytes = 12 * 1024 * 1024;
    private const int MaximumTransientRetries = 2;
    private static readonly TimeSpan RequestSpacing = TimeSpan.FromMilliseconds(1500);
    private static readonly HttpClient Client = CreateClient(TimeSpan.FromSeconds(20));
    private static readonly HttpClient ImageClient = CreateClient(TimeSpan.FromSeconds(60));
    private static readonly SemaphoreSlim _throttle = new(1, 1);
    private static DateTimeOffset _lastRequest = DateTimeOffset.MinValue;

    /// <summary>Active biography and image source; configurable from settings.</summary>
    public static ArtistInfoSource Source { get; set; } = ArtistInfoSource.Wikipedia;

    /// <summary>Last.fm API key; required when <see cref="Source"/> is <see cref="ArtistInfoSource.LastFm"/>.</summary>
    public static string? LastFmApiKey { get; set; }

    /// <summary>Fanart.tv API key used to prefer curated artist thumbnails when configured.</summary>
    public static string? FanartTvApiKey { get; set; }

    /// <summary>Diagnostic message from the most recent image download attempt, or <see langword="null"/> on success.</summary>
    public static string? LastImageDiagnostic { get; private set; }

    /// <summary>
    /// Downloads a biography and optional image for the given artist from the configured source.
    /// Returns <see langword="null"/> when the artist cannot be found or <paramref name="artistName"/> is empty.
    /// Throws <see cref="ArtistProfileUnavailableException"/> for temporary provider failures.
    /// </summary>
    /// <param name="artistId">Database artist ID used to name the image file on disk.</param>
    /// <param name="artistName">Artist name to search for.</param>
    /// <param name="language">Preferred content language: en, de, fr, es, ru, zh, or hi.</param>
    /// <param name="downloadImage">Whether to also attempt downloading an artist image.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="musicBrainzArtistId">Known MusicBrainz artist ID used for exact Fanart.tv matching.</param>
    /// <returns>The downloaded profile, or <see langword="null"/> when no profile was found.</returns>
    public static async Task<ArtistProfileDownload?> DownloadAsync(
        long artistId,
        string artistName,
        string language,
        bool downloadImage = true,
        CancellationToken cancellationToken = default,
        string? musicBrainzArtistId = null)
        => await DownloadAsync(
            artistId,
            artistName,
            language,
            Source,
            LastFmApiKey,
            downloadImage,
            cancellationToken,
            musicBrainzArtistId);

    /// <summary>
    /// Downloads a biography and optional image for the given artist from the requested source.
    /// Returns <see langword="null"/> when the artist cannot be found or <paramref name="artistName"/> is empty.
    /// Throws <see cref="ArtistProfileUnavailableException"/> for temporary provider failures.
    /// </summary>
    /// <param name="artistId">Database artist ID used to name the image file on disk.</param>
    /// <param name="artistName">Artist name to search for.</param>
    /// <param name="language">Preferred content language: en, de, fr, es, ru, zh, or hi.</param>
    /// <param name="source">Biography source to query first.</param>
    /// <param name="lastFmApiKey">Last.fm API key used when <paramref name="source"/> is <see cref="ArtistInfoSource.LastFm"/>.</param>
    /// <param name="downloadImage">Whether to also attempt downloading an artist image.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="musicBrainzArtistId">Known MusicBrainz artist ID used for exact Fanart.tv matching.</param>
    /// <returns>The downloaded profile, or <see langword="null"/> when no profile was found.</returns>
    public static async Task<ArtistProfileDownload?> DownloadAsync(
        long artistId,
        string artistName,
        string language,
        ArtistInfoSource source,
        string? lastFmApiKey,
        bool downloadImage = true,
        CancellationToken cancellationToken = default,
        string? musicBrainzArtistId = null)
        => await DownloadAsync(
            artistId,
            artistName,
            language,
            source,
            lastFmApiKey,
            downloadImage,
            cancellationToken,
            musicBrainzArtistId,
            FanartTvApiKey);

    /// <summary>Core download implementation with injectable providers and request spacing.</summary>
    /// <param name="artistId">Database artist ID used to name the image file on disk.</param>
    /// <param name="artistName">Artist name or explicit lookup query.</param>
    /// <param name="language">Preferred content language.</param>
    /// <param name="source">Biography source to query first.</param>
    /// <param name="lastFmApiKey">Optional Last.fm API key.</param>
    /// <param name="downloadImage">Whether to also attempt downloading an artist image.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="musicBrainzArtistId">Known MusicBrainz artist ID for Fanart.tv matching.</param>
    /// <param name="fanartTvApiKey">Optional Fanart.tv API key.</param>
    /// <param name="apiClient">Optional HTTP client used for text provider requests.</param>
    /// <param name="imageClient">Optional HTTP client used for image transfers.</param>
    /// <param name="requestSpacing">Optional minimum interval between provider requests.</param>
    /// <param name="fanartDownloader">Optional curated-image downloader used by tests.</param>
    /// <returns>The downloaded profile, or <see langword="null"/> when no profile was found.</returns>
    internal static async Task<ArtistProfileDownload?> DownloadAsync(
        long artistId,
        string artistName,
        string language,
        ArtistInfoSource source,
        string? lastFmApiKey,
        bool downloadImage,
        CancellationToken cancellationToken,
        string? musicBrainzArtistId,
        string? fanartTvApiKey,
        HttpClient? apiClient = null,
        HttpClient? imageClient = null,
        TimeSpan? requestSpacing = null,
        Func<long, string, string?, string, CancellationToken, Task<string?>>? fanartDownloader = null)
    {
        if (string.IsNullOrWhiteSpace(artistName))
            return null;

        var lookupName = ArtistNameNormalizer.NormalizeDisplayName(artistName);
        if (lookupName.Length == 0)
            return null;

        LastImageDiagnostic = null;
        language = language is "de" or "fr" or "es" or "ru" or "zh" or "hi" ? language : "en";
        var textClient = apiClient ?? Client;
        var images = imageClient ?? ImageClient;
        var spacing = requestSpacing ?? RequestSpacing;

        // Curated Fanart.tv images are preferred over biography-provider images.
        // The provider image is only downloaded when Fanart.tv yields no image.
        string? fanartPath = null;
        if (downloadImage && !string.IsNullOrWhiteSpace(fanartTvApiKey))
        {
            try
            {
                fanartPath = await (fanartDownloader ?? DownloadFanartAsync)(
                    artistId,
                    lookupName,
                    musicBrainzArtistId,
                    fanartTvApiKey,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                // A curated-image failure must never discard an available biography.
                LastImageDiagnostic = $"Fanart.tv: {exception.GetType().Name}";
            }
        }

        var downloadProviderImage = downloadImage && fanartPath is null;
        ArtistProfileDownload? result = null;
        if (source == ArtistInfoSource.LastFm)
        {
            ArtistProfileUnavailableException? lastFmFailure = null;
            try
            {
                result = await DownloadFromLastFmAsync(
                    artistId, lookupName, language, lastFmApiKey, downloadProviderImage,
                    textClient, images, spacing, cancellationToken);
            }
            catch (ArtistProfileUnavailableException exception)
            {
                lastFmFailure = exception;
            }

            if (result is null)
            {
                try
                {
                    result = await DownloadFromWikipediaAsync(
                        artistId, lookupName, language, downloadProviderImage,
                        textClient, images, spacing, cancellationToken);
                }
                catch (ArtistProfileUnavailableException) when (lastFmFailure is not null)
                {
                    throw lastFmFailure;
                }

                if (result is null && lastFmFailure is not null)
                    throw lastFmFailure;
            }
        }
        else
        {
            result = await DownloadFromWikipediaAsync(
                artistId, lookupName, language, downloadProviderImage,
                textClient, images, spacing, cancellationToken);
        }

        if (result is not null && fanartPath is not null)
            result = result with { ImagePath = fanartPath };

        return result;
    }

    /// <summary>Downloads a biography and optional image from Wikipedia.</summary>
    /// <param name="artistId">Cache identity for the downloaded image.</param>
    /// <param name="artistName">Normalized lookup name.</param>
    /// <param name="language">Wikipedia language code.</param>
    /// <param name="downloadImage">Whether to attempt an image download.</param>
    /// <param name="client">HTTP client for API requests.</param>
    /// <param name="imageClient">HTTP client for image transfers.</param>
    /// <param name="spacing">Minimum interval between requests.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The downloaded profile, or <see langword="null"/> when no matching page exists.</returns>
    private static async Task<ArtistProfileDownload?> DownloadFromWikipediaAsync(
        long artistId,
        string artistName,
        string language,
        bool downloadImage,
        HttpClient client,
        HttpClient imageClient,
        TimeSpan spacing,
        CancellationToken cancellationToken)
    {
        var musicTerm = GetMusicTerm(language);
        var page = await SearchPageAsync(
                       client, spacing, language, $"{artistName} {musicTerm}", artistName,
                       cancellationToken, minimumTitleTier: 3)
                   ?? await SearchPageAsync(
                       client, spacing, language, BuildQuotedQuery(artistName), artistName,
                       cancellationToken, minimumTitleTier: 3)
                   ?? await SearchPageAsync(
                       client, spacing, language, BuildTitleQuery(artistName, GetGroupTerm(language)),
                       artistName, cancellationToken, limit: 10, minimumTitleTier: 3);
        if (page is null)
            return null;

        var biography = page.Value.TryGetProperty("extract", out var extractElement) &&
                        extractElement.ValueKind == JsonValueKind.String
            ? extractElement.GetString()?.Trim()
            : null;
        var sourceUrl = page.Value.TryGetProperty("fullurl", out var fullUrlElement) &&
                        fullUrlElement.ValueKind == JsonValueKind.String
            ? fullUrlElement.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(biography) || string.IsNullOrWhiteSpace(sourceUrl))
            return null;

        string? imagePath = null;
        if (downloadImage)
        {
            var imageUrl = GetImageUrl(page.Value);
            if (imageUrl is not null)
                imagePath = await TryDownloadImageAsync(
                    artistId, imageUrl, imageClient, spacing, cancellationToken);
        }

        return new ArtistProfileDownload(biography, imagePath, sourceUrl, language);
    }

    /// <summary>Downloads a biography and optional image from Last.fm.</summary>
    /// <param name="artistId">Cache identity for the downloaded image.</param>
    /// <param name="artistName">Normalized lookup name.</param>
    /// <param name="language">Preferred content language.</param>
    /// <param name="lastFmApiKey">Last.fm API key.</param>
    /// <param name="downloadImage">Whether to attempt an image download.</param>
    /// <param name="client">HTTP client for API requests.</param>
    /// <param name="imageClient">HTTP client for image transfers.</param>
    /// <param name="spacing">Minimum interval between requests.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The downloaded profile, or <see langword="null"/> when Last.fm has no usable result.</returns>
    private static async Task<ArtistProfileDownload?> DownloadFromLastFmAsync(
        long artistId,
        string artistName,
        string language,
        string? lastFmApiKey,
        bool downloadImage,
        HttpClient client,
        HttpClient imageClient,
        TimeSpan spacing,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(lastFmApiKey))
            return null;

        var name = Uri.EscapeDataString(artistName);
        var uri =
            $"https://ws.audioscrobbler.com/2.0/?method=artist.getinfo" +
            $"&artist={name}&api_key={Uri.EscapeDataString(lastFmApiKey)}&format=json&lang={language}";

        using var response = await SendWithRetryAsync(
            client, () => CreateJsonRequest(uri), spacing, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
        {
            // Last.fm reports "artist not found" and invalid keys as an API error payload.
            // Falling back to Wikipedia is more useful than reporting a temporary outage.
            if (await IsLastFmApiErrorAsync(response, cancellationToken))
                return null;
            throw CreateUnavailableException(response);
        }

        JsonElement document;
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            document = await JsonSerializer.DeserializeAsync<JsonElement>(
                stream, cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new ArtistProfileUnavailableException(
                "The artist profile provider returned an invalid payload.", exception);
        }

        if (document.ValueKind != JsonValueKind.Object ||
            !document.TryGetProperty("artist", out var artistEl) ||
            artistEl.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? biography = null;
        if (artistEl.TryGetProperty("bio", out var bio) && bio.ValueKind == JsonValueKind.Object)
        {
            if (bio.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                biography = CleanLastFmBiography(content.GetString());
            }
            if (string.IsNullOrWhiteSpace(biography) &&
                bio.TryGetProperty("summary", out var summary) &&
                summary.ValueKind == JsonValueKind.String)
            {
                biography = CleanLastFmBiography(summary.GetString());
            }
        }
        if (string.IsNullOrWhiteSpace(biography))
            return null;

        var sourceUrl = artistEl.TryGetProperty("url", out var urlEl) &&
                        urlEl.ValueKind == JsonValueKind.String
            ? urlEl.GetString()
            : null;
        // "+nodirect" signalisiert, dass Last.fm den Künstler nicht gefunden hat.
        if (string.IsNullOrWhiteSpace(sourceUrl) ||
            sourceUrl.Contains("+nodirect", StringComparison.OrdinalIgnoreCase))
            return null;

        string? imagePath = null;
        if (downloadImage &&
            artistEl.TryGetProperty("image", out var images) &&
            images.ValueKind == JsonValueKind.Array)
        {
            var preference = new[] { "mega", "extralarge", "large", "medium", "small" };
            var bySize = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var image in images.EnumerateArray())
            {
                if (image.ValueKind != JsonValueKind.Object) continue;
                if (!image.TryGetProperty("size", out var sizeElement) ||
                    sizeElement.ValueKind != JsonValueKind.String) continue;
                var size = sizeElement.GetString();
                if (size is null) continue;
                if (!image.TryGetProperty("#text", out var textElement) ||
                    textElement.ValueKind != JsonValueKind.String) continue;
                var url = textElement.GetString();
                // Skip empty strings and the well-known Last.fm placeholder hash
                if (string.IsNullOrWhiteSpace(url) ||
                    url.Contains("2a96cbd8b46e442fc41c2b86b821562f", StringComparison.Ordinal))
                    continue;
                bySize.TryAdd(size, url);
            }

            if (bySize.Count == 0)
            {
                LastImageDiagnostic = "Last.fm: keine Bilder (API deprecated seit 2019)";
            }
            else
            {
                string? imageUrl = null;
                foreach (var preferenceSize in preference)
                    if (bySize.TryGetValue(preferenceSize, out imageUrl)) break;
                if (imageUrl is not null)
                {
                    imagePath = await TryDownloadImageAsync(
                        artistId, imageUrl, imageClient, spacing, cancellationToken);
                }
            }
        }
        else if (downloadImage)
        {
            LastImageDiagnostic = "Last.fm: kein 'image'-Feld in der API-Antwort";
        }

        // Last.fm deprecated community images in 2019 – fall back to Wikipedia for the image.
        // Try the UI language first, then English (English Wikipedia has the best coverage).
        if (downloadImage && imagePath is null)
        {
            imagePath = await TryDownloadWikipediaImageAsync(
                artistId, artistName, language, client, imageClient, spacing, cancellationToken);
        }

        return new ArtistProfileDownload(biography, imagePath, sourceUrl, language);
    }

    /// <summary>Finds a Wikipedia image for an artist whose Last.fm biography already succeeded.</summary>
    /// <param name="artistId">Cache identity for the downloaded image.</param>
    /// <param name="artistName">Normalized lookup name.</param>
    /// <param name="language">Preferred Wikipedia language.</param>
    /// <param name="client">HTTP client for API requests.</param>
    /// <param name="imageClient">HTTP client for image transfers.</param>
    /// <param name="spacing">Minimum interval between requests.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The downloaded image path, or <see langword="null"/> when no usable image exists.</returns>
    private static async Task<string?> TryDownloadWikipediaImageAsync(
        long artistId,
        string artistName,
        string language,
        HttpClient client,
        HttpClient imageClient,
        TimeSpan spacing,
        CancellationToken cancellationToken)
    {
        try
        {
            var languagesToTry = language == "en"
                ? new[] { "en" }
                : new[] { language, "en" };
            foreach (var lang in languagesToTry)
            {
                var musicTerm = GetMusicTerm(lang);
                var wikiPage = await SearchPageAsync(
                    client, spacing, lang, $"{artistName} {musicTerm}", artistName, cancellationToken);
                if (wikiPage is null)
                    wikiPage = await SearchPageAsync(
                        client, spacing, lang, BuildQuotedQuery(artistName), artistName, cancellationToken);
                if (wikiPage is null)
                {
                    LastImageDiagnostic = $"Wikipedia ({lang}): keine Seite für den Künstler gefunden";
                    continue;
                }

                var wikiImageUrl = GetImageUrl(wikiPage.Value);
                if (wikiImageUrl is null)
                {
                    LastImageDiagnostic = $"Wikipedia ({lang}): Seite gefunden, kein Bild-URL in Antwort";
                    continue;
                }

                var path = await TryDownloadImageAsync(
                    artistId, wikiImageUrl, imageClient, spacing, cancellationToken);
                if (path is not null)
                {
                    LastImageDiagnostic = null;
                    return path;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // The Last.fm biography remains usable even when its Wikipedia image fallback fails.
            LastImageDiagnostic = $"Wikipedia-Bild: {exception.GetType().Name}";
        }

        return null;
    }

    /// <summary>Searches one provider query and selects the best artist candidate.</summary>
    /// <param name="client">HTTP client for API requests.</param>
    /// <param name="spacing">Minimum interval between requests.</param>
    /// <param name="language">Wikipedia language code.</param>
    /// <param name="gsrSearch">Search expression.</param>
    /// <param name="preferTitle">Artist name used to rank candidates.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="limit">Maximum provider results to inspect.</param>
    /// <param name="minimumTitleTier">Minimum accepted title relation for the fallback query.</param>
    /// <returns>The selected page, or <see langword="null"/> when no candidate qualifies.</returns>
    private static async Task<JsonElement?> SearchPageAsync(
        HttpClient client,
        TimeSpan spacing,
        string language,
        string gsrSearch,
        string preferTitle,
        CancellationToken cancellationToken,
        int limit = 5,
        int minimumTitleTier = 1)
    {
        var query = Uri.EscapeDataString(gsrSearch);
        var uri =
            $"https://{language}.wikipedia.org/w/api.php" +
            $"?action=query&generator=search&gsrsearch={query}&gsrnamespace=0&gsrlimit={limit}" +
            "&prop=extracts%7Cpageimages%7Cinfo%7Cdescription%7Cpageprops" +
            "&exintro=1&explaintext=1" +
            "&piprop=thumbnail%7Coriginal&pithumbsize=1000&inprop=url" +
            "&format=json&formatversion=2&origin=*";

        using var response = await SendWithRetryAsync(
            client, () => CreateJsonRequest(uri), spacing, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw CreateUnavailableException(response);

        JsonElement document;
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            document = await JsonSerializer.DeserializeAsync<JsonElement>(
                stream, cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new ArtistProfileUnavailableException(
                "The artist profile provider returned an invalid payload.", exception);
        }

        if (document.ValueKind != JsonValueKind.Object ||
            !document.TryGetProperty("query", out var queryElement) ||
            !queryElement.TryGetProperty("pages", out var pagesElement) ||
            pagesElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        JsonElement? selected = null;
        var selectedScore = int.MinValue;
        foreach (var candidate in pagesElement.EnumerateArray())
        {
            if (candidate.ValueKind != JsonValueKind.Object) continue;
            if (!candidate.TryGetProperty("title", out var titleElement) ||
                titleElement.ValueKind != JsonValueKind.String) continue;
            var title = titleElement.GetString();
            if (string.IsNullOrWhiteSpace(title)) continue;

            var description = candidate.TryGetProperty("description", out var descriptionElement) &&
                              descriptionElement.ValueKind == JsonValueKind.String
                ? descriptionElement.GetString()
                : null;
            var extract = candidate.TryGetProperty("extract", out var extractElement) &&
                          extractElement.ValueKind == JsonValueKind.String
                ? extractElement.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(extract)) continue;

            var isDisambiguation =
                candidate.TryGetProperty("pageprops", out var pageProps) &&
                pageProps.ValueKind == JsonValueKind.Object &&
                pageProps.TryGetProperty("disambiguation", out _);
            var hasImage =
                (candidate.TryGetProperty("thumbnail", out var thumbnail) &&
                 thumbnail.ValueKind == JsonValueKind.Object) ||
                (candidate.TryGetProperty("original", out var original) &&
                 original.ValueKind == JsonValueKind.Object);

            var score = ArtistProfileMatcher.Score(
                preferTitle, title, description, extract, isDisambiguation, hasImage,
                minimumTitleTier);
            if (score is not int value || value <= selectedScore) continue;
            selectedScore = value;
            selected = candidate;
        }

        return selected;
    }

    /// <summary>Sends one provider request with bounded retries for temporary HTTP failures.</summary>
    /// <param name="client">HTTP client for the request.</param>
    /// <param name="requestFactory">Creates a fresh request for each attempt.</param>
    /// <param name="spacing">Minimum interval between requests.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The final response, including a non-success response after retries are exhausted.</returns>
    private static async Task<HttpResponseMessage> SendWithRetryAsync(
        HttpClient client,
        Func<HttpRequestMessage> requestFactory,
        TimeSpan spacing,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            await ThrottleAsync(spacing, cancellationToken);
            using var request = requestFactory();
            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ArtistProfileUnavailableException(
                    "The artist profile request timed out.");
            }
            catch (HttpRequestException exception)
            {
                throw new ArtistProfileUnavailableException(
                    "The artist profile request failed.", exception);
            }

            if (!IsTransient(response.StatusCode) || attempt >= MaximumTransientRetries)
                return response;

            var delay = GetRetryDelay(response) ?? TimeSpan.FromSeconds(2 << attempt);
            response.Dispose();
            await Task.Delay(delay, cancellationToken);
        }
    }

    /// <summary>Determines whether a provider response is worth retrying.</summary>
    /// <param name="statusCode">Response status code.</param>
    /// <returns><see langword="true"/> for rate limiting and server-side temporary failures.</returns>
    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError
            or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable
            or HttpStatusCode.GatewayTimeout;

    /// <summary>Reads a bounded server-requested retry delay.</summary>
    /// <param name="response">Provider response.</param>
    /// <returns>The requested delay, or <see langword="null"/> when the provider supplied none.</returns>
    private static TimeSpan? GetRetryDelay(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is TimeSpan delta)
            return ClampDelay(delta);
        if (retryAfter?.Date is DateTimeOffset date)
            return ClampDelay(date - DateTimeOffset.UtcNow);
        return null;
    }

    /// <summary>Clamps a provider retry delay to a bounded user-visible wait.</summary>
    /// <param name="delay">Requested delay.</param>
    /// <returns>A non-negative delay of at most ten seconds.</returns>
    private static TimeSpan ClampDelay(TimeSpan delay) =>
        delay < TimeSpan.Zero ? TimeSpan.Zero
        : delay > TimeSpan.FromSeconds(10) ? TimeSpan.FromSeconds(10)
        : delay;

    /// <summary>Creates a provider-unavailable exception without exposing provider URLs.</summary>
    /// <param name="response">Failed provider response.</param>
    /// <returns>The provider-neutral exception.</returns>
    private static ArtistProfileUnavailableException CreateUnavailableException(
        HttpResponseMessage response) =>
        new($"The artist profile provider returned HTTP {(int)response.StatusCode}.");

    /// <summary>Detects a structured Last.fm API error such as an unknown artist or invalid key.</summary>
    /// <param name="response">Non-success provider response.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> when the payload carries a Last.fm error code.</returns>
    private static async Task<bool> IsLastFmApiErrorAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(
                stream, cancellationToken: cancellationToken);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("error", out var error) &&
                   error.ValueKind is JsonValueKind.Number or JsonValueKind.String;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
    }

    /// <summary>Stages provider content through the shared serialized image writer.</summary>
    /// <param name="artistId">Artist or temporary cache identifier used as the file-name stem.</param>
    /// <param name="content">Caller-owned downloaded content; its stream remains caller-owned.</param>
    /// <param name="imageUrl">Transient URL used only for extension fallback.</param>
    /// <param name="cancellationToken">Cancellation during admission or staging.</param>
    /// <returns>The published path, or null when no supported image format can be resolved.</returns>
    internal static async Task<string?> SaveDownloadedImageAsync(long artistId, HttpContent content,
        string imageUrl, CancellationToken cancellationToken)
    {
        if (!TryResolveImageFormat(
                content.Headers.ContentType?.MediaType, imageUrl, out var mimeType, out _))
        {
            return null;
        }

        var source = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await ArtistImageSearchService.SaveImageStreamAsync(
                artistId, source, mimeType, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Downloads the preferred curated Fanart.tv artist image.</summary>
    /// <param name="artistId">Cache identity for the image.</param>
    /// <param name="artistName">Normalized lookup name.</param>
    /// <param name="musicBrainzArtistId">Known MusicBrainz artist ID, or <see langword="null"/>.</param>
    /// <param name="apiKey">Fanart.tv API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The published image path, or <see langword="null"/> when no curated image exists.</returns>
    private static Task<string?> DownloadFanartAsync(
        long artistId,
        string artistName,
        string? musicBrainzArtistId,
        string apiKey,
        CancellationToken cancellationToken) =>
        FanartTvArtistImageService.DownloadBestAsync(
            artistId, artistName, musicBrainzArtistId, apiKey, cancellationToken);

    /// <summary>Downloads and stages one artist image, preserving the biography on every failure.</summary>
    /// <param name="artistId">Cache identity for the image.</param>
    /// <param name="imageUrl">Provider image URL used only for this request.</param>
    /// <param name="imageClient">HTTP client for image transfers.</param>
    /// <param name="spacing">Minimum interval between requests.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The published image path, or <see langword="null"/> when the image cannot be used.</returns>
    private static async Task<string?> TryDownloadImageAsync(
        long artistId,
        string imageUrl,
        HttpClient imageClient,
        TimeSpan spacing,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendWithRetryAsync(
                imageClient, () => CreateImageRequest(imageUrl), spacing, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LastImageDiagnostic = $"Bild-Download HTTP {(int)response.StatusCode}";
                return null;
            }

            if (!TryResolveImageFormat(
                    response.Content.Headers.ContentType?.MediaType,
                    imageUrl,
                    out var mimeType,
                    out var formatDiagnostic))
            {
                LastImageDiagnostic = formatDiagnostic;
                return null;
            }

            if (response.Content.Headers.ContentLength is > MaximumImageBytes)
            {
                LastImageDiagnostic = "Bild-Download: Datei zu groß";
                return null;
            }

            var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            var path = await ArtistImageSearchService.SaveImageStreamAsync(
                artistId, source, mimeType, cancellationToken, MaximumImageBytes);
            LastImageDiagnostic = null;
            return path;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            LastImageDiagnostic = "Bild-Download: Zeitüberschreitung";
            return null;
        }
        catch (ArtistProfileUnavailableException)
        {
            LastImageDiagnostic = "Bild-Download: Netzwerkfehler";
            return null;
        }
        catch (InvalidDataException)
        {
            LastImageDiagnostic = "Bild-Download: leere oder zu große Antwort";
            return null;
        }
        catch (IOException)
        {
            LastImageDiagnostic = "Bild-Download: Schreibfehler";
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            LastImageDiagnostic = "Bild-Download: Schreibfehler";
            return null;
        }
    }

    /// <summary>Resolves a supported bitmap format from the response type or URL extension.</summary>
    /// <param name="mediaType">Provider media type, when supplied.</param>
    /// <param name="imageUrl">Provider image URL used for extension fallback.</param>
    /// <param name="mimeType">Resolved MIME type for the cache writer.</param>
    /// <param name="diagnostic">User-visible explanation when the format is rejected.</param>
    /// <returns><see langword="true"/> when the image is a supported bitmap.</returns>
    private static bool TryResolveImageFormat(
        string? mediaType,
        string imageUrl,
        out string mimeType,
        out string diagnostic)
    {
        mimeType = "image/jpeg";
        diagnostic = string.Empty;

        switch (mediaType?.ToLowerInvariant())
        {
            case "image/png":
            case "image/x-png":
                mimeType = "image/png";
                return true;
            case "image/webp":
                mimeType = "image/webp";
                return true;
            case "image/gif":
                mimeType = "image/gif";
                return true;
            case "image/bmp":
            case "image/x-ms-bmp":
                mimeType = "image/bmp";
                return true;
            case "image/jpeg":
            case "image/jpg":
            case "image/pjpeg":
                mimeType = "image/jpeg";
                return true;
            case "image/svg+xml":
            case "image/tiff":
            case "image/x-tiff":
            case "application/pdf":
            case "application/postscript":
            case "image/vnd.djvu":
                diagnostic = $"Bild-Download: nicht unterstütztes Format '{mediaType}'";
                return false;
        }

        if (mediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true)
        {
            diagnostic = $"Bild-Download: nicht unterstütztes Format '{mediaType}'";
            return false;
        }

        var urlPath = imageUrl.Split('?', '#')[0];
        var extension = Path.GetExtension(urlPath).ToLowerInvariant();
        switch (extension)
        {
            case ".png":
                mimeType = "image/png";
                return true;
            case ".webp":
                mimeType = "image/webp";
                return true;
            case ".gif":
                mimeType = "image/gif";
                return true;
            case ".bmp":
                mimeType = "image/bmp";
                return true;
            case ".jpeg":
            case ".jpg":
                mimeType = "image/jpeg";
                return true;
            case ".svg":
            case ".tif":
            case ".tiff":
            case ".pdf":
                diagnostic = "Bild-Download: nicht unterstütztes Bildformat";
                return false;
            default:
                diagnostic = $"Bild-Download: unbekannter Content-Type '{mediaType}', keine Bildendung in URL";
                return false;
        }
    }

    /// <summary>Throttles provider requests and honors cancellation while waiting.</summary>
    /// <param name="spacing">Minimum interval between requests.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task completing after the request spacing has elapsed.</returns>
    private static async Task ThrottleAsync(TimeSpan spacing, CancellationToken cancellationToken)
    {
        await _throttle.WaitAsync(cancellationToken);
        try
        {
            if (spacing > TimeSpan.Zero)
            {
                var jitter = TimeSpan.FromMilliseconds(Random.Shared.Next(0, 250));
                var wait = _lastRequest + spacing + jitter - DateTimeOffset.UtcNow;
                if (wait > TimeSpan.Zero)
                    await Task.Delay(wait, cancellationToken);
            }
            _lastRequest = DateTimeOffset.UtcNow;
        }
        finally
        {
            _throttle.Release();
        }
    }

    /// <summary>Creates a JSON API request.</summary>
    /// <param name="uri">Absolute request URI.</param>
    /// <returns>The request for one attempt.</returns>
    private static HttpRequestMessage CreateJsonRequest(string uri) => new(HttpMethod.Get, uri);

    /// <summary>Creates an image request with a Wikimedia-compatible referrer.</summary>
    /// <param name="imageUrl">Absolute image URL.</param>
    /// <returns>The request for one attempt.</returns>
    private static HttpRequestMessage CreateImageRequest(string imageUrl)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, imageUrl);
        // Wikimedia CDN erwartet einen Referer, der auf eine Wikipedia-Seite zeigt.
        request.Headers.Referrer = new Uri("https://en.wikipedia.org/");
        request.Headers.Accept.ParseAdd("image/*");
        return request;
    }

    /// <summary>Builds a quoted lookup query without unbalanced quotes.</summary>
    /// <param name="artistName">Normalized lookup name.</param>
    /// <returns>The quoted search expression.</returns>
    private static string BuildQuotedQuery(string artistName) =>
        $"\"{artistName.Replace('"', ' ').Trim()}\"";

    /// <summary>Builds an exact-title search used only when the broader queries find no candidate.</summary>
    /// <param name="artistName">Normalized lookup name.</param>
    /// <param name="groupTerm">Localized musical-group term.</param>
    /// <returns>The exact-title search expression.</returns>
    private static string BuildTitleQuery(string artistName, string groupTerm)
    {
        var sanitized = artistName.Replace('"', ' ').Trim();
        return $"intitle:\"{sanitized}\" {groupTerm}";
    }

    /// <summary>Returns the localized Wikipedia music term.</summary>
    /// <param name="language">Wikipedia language code.</param>
    /// <returns>The music term appended to the first search query.</returns>
    private static string GetMusicTerm(string language) => language switch
    {
        "de" => "Musiker",
        "fr" => "musicien",
        "es" => "músico",
        "ru" => "музыкант",
        "zh" => "音乐家",
        "hi" => "संगीतकार",
        _ => "musician"
    };

    /// <summary>Returns the localized musical-group term used by the exact-title fallback.</summary>
    /// <param name="language">Wikipedia language code.</param>
    /// <returns>The localized group term.</returns>
    private static string GetGroupTerm(string language) => language switch
    {
        "de" => "Band",
        "fr" => "groupe",
        "es" => "grupo",
        "ru" => "группа",
        "zh" => "乐队",
        "hi" => "बैंड",
        _ => "band"
    };

    /// <summary>Resolves the preferred page image URL without downloading the full original first.</summary>
    /// <param name="page">Wikipedia page element.</param>
    /// <returns>An absolute image URL, or <see langword="null"/>.</returns>
    private static string? GetImageUrl(JsonElement page)
    {
        if (page.TryGetProperty("thumbnail", out var thumbnail) &&
            thumbnail.ValueKind == JsonValueKind.Object &&
            thumbnail.TryGetProperty("source", out var thumbnailSource) &&
            thumbnailSource.ValueKind == JsonValueKind.String &&
            IsHttpUrl(thumbnailSource.GetString()))
        {
            return thumbnailSource.GetString();
        }
        if (page.TryGetProperty("original", out var original) &&
            original.ValueKind == JsonValueKind.Object &&
            original.TryGetProperty("source", out var originalSource) &&
            originalSource.ValueKind == JsonValueKind.String &&
            IsHttpUrl(originalSource.GetString()))
        {
            return originalSource.GetString();
        }
        return null;
    }

    /// <summary>Checks for an absolute HTTP or HTTPS URL.</summary>
    /// <param name="value">Candidate URL.</param>
    /// <returns><see langword="true"/> for an absolute web URL.</returns>
    private static bool IsHttpUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https";

    private static string? CleanLastFmBiography(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        // "Read more on Last.fm"-Link am Ende entfernen, dann alle übrigen Tags
        var text = Regex.Replace(raw,
            @"<a\s[^>]*>\s*Read more on Last\.fm\s*</a>",
            "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", "");
        text = text.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">")
                   .Replace("&quot;", "\"").Replace("&#39;", "'").Replace("&nbsp;", " ");
        text = Regex.Replace(text, @"[ \t]{2,}", " ");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>Creates the shared provider client with a descriptive user agent.</summary>
    /// <param name="timeout">Per-request timeout.</param>
    /// <returns>A configured HTTP client.</returns>
    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        // Wikimedia requires a descriptive user agent with a contact location.
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Orynivo/1.0 (https://github.com/bschlaack/Orynivo; artist metadata)");
        return client;
    }
}
