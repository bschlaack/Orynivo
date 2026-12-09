using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Orynivo.Library;
using Xunit;

namespace Orynivo.Core.Tests;

/// <summary>Verifies provider isolation, image validation, retries and candidate selection.</summary>
[Collection(ArtistImageCacheCollection.Name)]
public sealed class ArtistProfileServiceTests
{
    private const string ArtistName = "Rammstein";
    private const string ThumbnailUrl = "https://thumb.invalid/artist.jpg";
    private const string OriginalUrl = "https://upload.invalid/artist-original.jpg";
    private static long _nextId = 2_000_000;

    /// <summary>An image failure keeps the downloaded biography and prefers the thumbnail.</summary>
    [Fact]
    public async Task DownloadPrefersThumbnailAndReturnsBiography()
    {
        var handler = new FakeHandler(request =>
        {
            var host = request.RequestUri!.Host;
            if (host == "de.wikipedia.org")
                return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                    "Rammstein ist eine deutsche Band.", ThumbnailUrl, OriginalUrl)));
            return ImageResponse([0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg");
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(client, "de", ArtistInfoSource.Wikipedia, downloadImage: true);

        Assert.NotNull(result);
        Assert.Contains("Rammstein", result.Biography);
        Assert.NotNull(result.ImagePath);
        Assert.Contains(handler.Urls, url => url.StartsWith(ThumbnailUrl, StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Urls, url => url.StartsWith(OriginalUrl, StringComparison.Ordinal));
    }

    /// <summary>A configured Fanart.tv image is used before the provider image is downloaded.</summary>
    [Fact]
    public async Task FanartPreferredBeforeProviderImage()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "de.wikipedia.org")
                return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                    "Rammstein ist eine deutsche Band.", ThumbnailUrl, null)));
            return ImageResponse([0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg");
        });
        using var client = new HttpClient(handler);
        var fanartPath = Path.Combine(Path.GetTempPath(), "orynivo-fanart-fixture.jpg");

        var result = await DownloadAsync(
            client,
            "de",
            ArtistInfoSource.Wikipedia,
            downloadImage: true,
            fanartTvApiKey: "fixture-key",
            fanartDownloader: (_, _, _, _, _) => Task.FromResult<string?>(fanartPath));

        Assert.NotNull(result);
        Assert.Equal(fanartPath, result.ImagePath);
        Assert.DoesNotContain(handler.Urls, url => url.StartsWith(ThumbnailUrl, StringComparison.Ordinal));
    }

    /// <summary>When Fanart.tv has no image, the provider image is downloaded as fallback.</summary>
    [Fact]
    public async Task FanartAbsenceFallsBackToProviderImage()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "de.wikipedia.org")
                return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                    "Rammstein ist eine deutsche Band.", ThumbnailUrl, null)));
            return ImageResponse([0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg");
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(
            client,
            "de",
            ArtistInfoSource.Wikipedia,
            downloadImage: true,
            fanartTvApiKey: "fixture-key",
            fanartDownloader: (_, _, _, _, _) => Task.FromResult<string?>(null));

        Assert.NotNull(result);
        Assert.NotNull(result.ImagePath);
        Assert.Contains(handler.Urls, url => url.StartsWith(ThumbnailUrl, StringComparison.Ordinal));
    }

    /// <summary>A Fanart.tv failure falls back to the provider image without discarding the biography.</summary>
    [Fact]
    public async Task FanartFailureFallsBackToProviderImage()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "de.wikipedia.org")
                return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                    "Rammstein ist eine deutsche Band.", ThumbnailUrl, null)));
            return ImageResponse([0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg");
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(
            client,
            "de",
            ArtistInfoSource.Wikipedia,
            downloadImage: true,
            fanartTvApiKey: "fixture-key",
            fanartDownloader: (_, _, _, _, _) => throw new HttpRequestException("Synthetic Fanart outage"));

        Assert.NotNull(result);
        Assert.NotNull(result.ImagePath);
        Assert.Contains(handler.Urls, url => url.StartsWith(ThumbnailUrl, StringComparison.Ordinal));
    }

    /// <summary>SVG logos are not published as JPEG artist photos.</summary>
    [Fact]
    public async Task SvgImageKeepsBiographyWithoutPublishing()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "de.wikipedia.org")
                return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                    "Rammstein ist eine deutsche Band.", "https://upload.invalid/logo.svg", null)));
            return ImageResponse(Encoding.UTF8.GetBytes("<svg/>"), "image/svg+xml");
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(client, "de", ArtistInfoSource.Wikipedia, downloadImage: true);

        Assert.NotNull(result);
        Assert.Null(result.ImagePath);
    }

    /// <summary>An empty image transfer keeps the biography and publishes nothing.</summary>
    [Fact]
    public async Task EmptyImageKeepsBiography()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "de.wikipedia.org")
                return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                    "Rammstein ist eine deutsche Band.", ThumbnailUrl, null)));
            return ImageResponse([], "image/jpeg");
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(client, "de", ArtistInfoSource.Wikipedia, downloadImage: true);

        Assert.NotNull(result);
        Assert.Null(result.ImagePath);
    }

    /// <summary>An explicitly oversized image is rejected before publication.</summary>
    [Fact]
    public async Task OversizedImageKeepsBiography()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "de.wikipedia.org")
                return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                    "Rammstein ist eine deutsche Band.", ThumbnailUrl, null)));
            var response = ImageResponse([0xFF, 0xD8], "image/jpeg");
            response.Content.Headers.ContentLength = 12L * 1024 * 1024 + 1;
            return response;
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(client, "de", ArtistInfoSource.Wikipedia, downloadImage: true);

        Assert.NotNull(result);
        Assert.Null(result.ImagePath);
    }

    /// <summary>An image timeout keeps the already downloaded biography.</summary>
    [Fact]
    public async Task ImageTimeoutKeepsBiography()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "de.wikipedia.org")
                return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                    "Rammstein ist eine deutsche Band.", ThumbnailUrl, null)));
            throw new TaskCanceledException();
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(client, "de", ArtistInfoSource.Wikipedia, downloadImage: true);

        Assert.NotNull(result);
        Assert.Null(result.ImagePath);
    }

    /// <summary>Rate limiting is retried with the provider delay and then reported as unavailable.</summary>
    [Fact]
    public async Task RateLimitedSearchThrowsUnavailableAfterRetries()
    {
        var handler = new FakeHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent(string.Empty)
            };
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero);
            return response;
        });
        using var client = new HttpClient(handler);

        var error = await Assert.ThrowsAsync<ArtistProfileUnavailableException>(
            () => DownloadAsync(client, "de", ArtistInfoSource.Wikipedia, downloadImage: false));

        Assert.IsType<ArtistProfileUnavailableException>(error);
        Assert.Equal(3, handler.Calls);
    }

    /// <summary>A definitive missing page is a normal empty result.</summary>
    [Fact]
    public async Task NotFoundReturnsNull()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(client, "de", ArtistInfoSource.Wikipedia, downloadImage: false);

        Assert.Null(result);
        Assert.Equal(3, handler.Calls);
    }

    /// <summary>A provider timeout is reported as unavailable instead of a no-result.</summary>
    [Fact]
    public async Task SearchTimeoutThrowsUnavailable()
    {
        var handler = new FakeHandler(_ => throw new TaskCanceledException());
        using var client = new HttpClient(handler);

        await Assert.ThrowsAsync<ArtistProfileUnavailableException>(
            () => DownloadAsync(client, "de", ArtistInfoSource.Wikipedia, downloadImage: false));
    }

    /// <summary>Caller cancellation propagates unchanged.</summary>
    [Fact]
    public async Task CallerCancellationPropagates()
    {
        var handler = new FakeHandler(_ => JsonResponse("{}"));
        using var client = new HttpClient(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ArtistProfileService.DownloadAsync(
                artistId: NextId(),
                artistName: ArtistName,
                language: "de",
                source: ArtistInfoSource.Wikipedia,
                lastFmApiKey: null,
                downloadImage: false,
                cancellationToken: cancellation.Token,
                musicBrainzArtistId: null,
                fanartTvApiKey: null,
                apiClient: client,
                imageClient: client,
                requestSpacing: TimeSpan.Zero));
    }

    /// <summary>A city, album and series article is rejected instead of becoming the biography.</summary>
    [Fact]
    public async Task WrongArticleIsRejected()
    {
        var handler = new FakeHandler(_ => JsonResponse(SearchPayload(
            Page("Chicago", "bevölkerungsreichste Stadt des US-Bundesstaats Illinois",
                "Chicago ist eine Stadt am Südwestufer des Michigansees."),
            Page("Chicago (Album)", "Album von Chicago",
                "Chicago ist das Debütalbum der Band Chicago."),
            Page("Chicago P.D.", "US-amerikanische Fernsehserie",
                "Chicago P.D. ist eine US-amerikanische Fernsehserie."))));
        using var client = new HttpClient(handler);

        var result = await ArtistProfileService.DownloadAsync(
            artistId: NextId(),
            artistName: "Chicago",
            language: "de",
            source: ArtistInfoSource.Wikipedia,
            lastFmApiKey: null,
            downloadImage: false,
            cancellationToken: default,
            musicBrainzArtistId: null,
            fanartTvApiKey: null,
            apiClient: client,
            imageClient: client,
            requestSpacing: TimeSpan.Zero);

        Assert.Null(result);
    }

    /// <summary>A music page with the expected disambiguator is accepted.</summary>
    [Fact]
    public async Task BandPageIsAccepted()
    {
        var handler = new FakeHandler(_ => JsonResponse(SearchPayload(
            Page("Chicago", "bevölkerungsreichste Stadt des US-Bundesstaats Illinois",
                "Chicago ist eine Stadt am Südwestufer des Michigansees."),
            Page("Chicago (Band)", "US-amerikanische Rockband",
                "Chicago ist eine US-amerikanische Rockband."))));
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(
            client, "de", ArtistInfoSource.Wikipedia, downloadImage: false, artistName: "Chicago");

        Assert.NotNull(result);
        Assert.Contains("Rockband", result.Biography);
    }

    /// <summary>A Last.fm biography with a null member falls back to Wikipedia instead of failing.</summary>
    [Fact]
    public async Task LastFmNullBiographyFallsBackToWikipedia()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "ws.audioscrobbler.com")
                return JsonResponse("""{"artist":{"bio":null,"url":"https://www.last.fm/music/Rammstein"}}""");
            return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                "Rammstein ist eine deutsche Band aus Berlin.")));
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(client, "de", ArtistInfoSource.LastFm, downloadImage: false);

        Assert.NotNull(result);
        Assert.Contains("Berlin", result.Biography);
    }

    /// <summary>A structured Last.fm API error falls back to Wikipedia instead of reporting an outage.</summary>
    [Fact]
    public async Task LastFmApiErrorFallsBackToWikipedia()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "ws.audioscrobbler.com")
                return JsonResponse("""{"message":"Invalid API key","error":10}""", HttpStatusCode.Forbidden);
            return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                "Rammstein ist eine deutsche Band aus Berlin.")));
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(client, "de", ArtistInfoSource.LastFm, downloadImage: false);

        Assert.NotNull(result);
        Assert.Contains("Berlin", result.Biography);
    }

    /// <summary>A Last.fm transport failure still uses a usable Wikipedia result.</summary>
    [Fact]
    public async Task LastFmTransportFailureFallsBackToWikipedia()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "ws.audioscrobbler.com")
                throw new HttpRequestException("Synthetic Last.fm outage");
            return JsonResponse(SearchPayload(Page("Rammstein", "deutsche Band",
                "Rammstein ist eine deutsche Band aus Berlin.")));
        });
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(client, "de", ArtistInfoSource.LastFm, downloadImage: false);

        Assert.NotNull(result);
        Assert.Contains("Berlin", result.Biography);
    }

    /// <summary>When both providers fail, the configured source's outage is reported.</summary>
    [Fact]
    public async Task BothProvidersUnavailableThrowsUnavailable()
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Host == "ws.audioscrobbler.com")
                throw new HttpRequestException("Synthetic Last.fm outage");
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });
        using var client = new HttpClient(handler);

        await Assert.ThrowsAsync<ArtistProfileUnavailableException>(
            () => DownloadAsync(client, "de", ArtistInfoSource.LastFm, downloadImage: false));
    }

    /// <summary>A documented stage name resolves the artist's civil-name page.</summary>
    [Fact]
    public async Task StageNameResolvesCivilNamePage()
    {
        var handler = new FakeHandler(_ => JsonResponse(SearchPayload(Page(
            "Jasmin Wagner",
            "deutsche Schauspielerin, Popsängerin und Moderatorin",
            "Jasmin Schütz (* 20. April 1980 in Hamburg) ist eine deutsche Schauspielerin, " +
            "Pop-Sängerin und Moderatorin. Sie wurde unter dem Künstlernamen Blümchen bekannt."))));
        using var client = new HttpClient(handler);

        var result = await DownloadAsync(
            client, "de", ArtistInfoSource.Wikipedia, downloadImage: false, artistName: "Blümchen");

        Assert.NotNull(result);
        Assert.Contains("Jasmin", result.Biography);
    }

    /// <summary>Creates a provider download against the synthetic transport.</summary>
    /// <param name="client">Synthetic HTTP client.</param>
    /// <param name="language">Profile language.</param>
    /// <param name="source">Biography source.</param>
    /// <param name="downloadImage">Whether an image is requested.</param>
    /// <returns>The provider result.</returns>
    private static Task<ArtistProfileDownload?> DownloadAsync(
        HttpClient client,
        string language,
        ArtistInfoSource source,
        bool downloadImage,
        string artistName = ArtistName,
        string? fanartTvApiKey = null,
        Func<long, string, string?, string, CancellationToken, Task<string?>>? fanartDownloader = null) =>
        ArtistProfileService.DownloadAsync(
            artistId: NextId(),
            artistName: artistName,
            language: language,
            source: source,
            lastFmApiKey: source == ArtistInfoSource.LastFm ? "fixture-key" : null,
            downloadImage: downloadImage,
            cancellationToken: default,
            musicBrainzArtistId: null,
            fanartTvApiKey: fanartTvApiKey,
            apiClient: client,
            imageClient: client,
            requestSpacing: TimeSpan.Zero,
            fanartDownloader: fanartDownloader);

    /// <summary>Returns a unique positive cache identity.</summary>
    /// <returns>The next identity.</returns>
    private static long NextId() => Interlocked.Add(ref _nextId, 2);

    /// <summary>Serializes a Wikipedia search response.</summary>
    /// <param name="pages">Synthetic pages.</param>
    /// <returns>The JSON payload.</returns>
    private static string SearchPayload(params object[] pages) =>
        JsonSerializer.Serialize(new { query = new { pages } });

    /// <summary>Builds one synthetic Wikipedia page.</summary>
    /// <param name="title">Page title.</param>
    /// <param name="description">Short description.</param>
    /// <param name="extract">Intro extract.</param>
    /// <param name="thumbnailUrl">Optional thumbnail URL.</param>
    /// <param name="originalUrl">Optional original URL.</param>
    /// <returns>An anonymous page payload.</returns>
    private static object Page(
        string title,
        string? description,
        string extract,
        string? thumbnailUrl = null,
        string? originalUrl = null)
    {
        var page = new Dictionary<string, object?>
        {
            ["title"] = title,
            ["description"] = description,
            ["extract"] = extract,
            ["fullurl"] = "https://de.wikipedia.org/wiki/" + Uri.EscapeDataString(title)
        };
        if (thumbnailUrl is not null)
            page["thumbnail"] = new { source = thumbnailUrl };
        if (originalUrl is not null)
            page["original"] = new { source = originalUrl };
        return page;
    }

    /// <summary>Creates a JSON response.</summary>
    /// <param name="json">Response body.</param>
    /// <param name="statusCode">Response status code.</param>
    /// <returns>The synthetic response.</returns>
    private static HttpResponseMessage JsonResponse(
        string json,
        HttpStatusCode statusCode = HttpStatusCode.OK) =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    /// <summary>Creates an image response.</summary>
    /// <param name="bytes">Image bytes.</param>
    /// <param name="contentType">Image content type.</param>
    /// <returns>The synthetic response.</returns>
    private static HttpResponseMessage ImageResponse(byte[] bytes, string contentType)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    /// <summary>Records requests and returns synthetic responses.</summary>
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        /// <summary>Initializes the handler with a response factory.</summary>
        /// <param name="respond">Response factory; may throw to simulate transport failures.</param>
        internal FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        /// <summary>Gets the number of sent requests.</summary>
        internal int Calls { get; private set; }

        /// <summary>Gets the requested URLs in order.</summary>
        internal List<string> Urls { get; } = [];

        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            Urls.Add(request.RequestUri!.ToString());
            return Task.FromResult(_respond(request));
        }
    }
}
