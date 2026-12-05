using System.Diagnostics;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Orynivo.Audio;
using Orynivo.Library;
using Orynivo.Server.Services;

namespace Orynivo.Server.Endpoints;

/// <summary>
/// Maps audio streaming and artwork endpoints under <c>/api/</c>.
/// </summary>
public static class StreamEndpoints
{
    /// <summary>
    /// Registers stream and artwork routes on <paramref name="app"/>.
    /// </summary>
    /// <param name="app">The endpoint route builder to register routes on.</param>
    public static void MapStreamEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAudioStreamEndpoints();
        var api = app.MapGroup("/api");

        // --- Artwork -------------------------------------------------------

        /// <summary>
        /// Serves album artwork by album database ID.
        /// Use <c>?size=96</c> or <c>?size=320</c> for thumbnails; omit for the original.
        /// </summary>
        api.MapGet("/artwork/album/{albumId:long}", (long albumId, int? size) =>
        {
            using var db = AudioDatabase.OpenDefault();
            var album = db.GetAlbumById(albumId);
            if (album is null) return Results.NotFound();

            var artworkPaths = db.EnsureArtworkFilesForAlbum(albumId);
            var path = SelectExistingArtworkPath(artworkPaths, size);
            if (path is null
                && LibraryScanner.RepairMissingAlbumArtwork(albumId))
            {
                artworkPaths = db.EnsureArtworkFilesForAlbum(albumId);
                path = SelectExistingArtworkPath(artworkPaths, size);
            }

            if (path is null) return Results.NotFound();
            return Results.File(path, GuessImageMimeType(path), enableRangeProcessing: false);
        });

        /// <summary>
        /// Stores uploaded album artwork bytes and attaches them to the album.
        /// </summary>
        api.MapPut("/artwork/album/{albumId:long}", async (long albumId, HttpRequest request) =>
        {
            var data = await ReadImageUploadAsync(request);
            if (data.Length == 0) return Results.BadRequest(new { error = "Artwork image data is required." });

            using var db = AudioDatabase.OpenDefault();
            return db.AttachArtworkToAlbum(albumId, data, request.ContentType)
                ? Results.NoContent()
                : Results.NotFound();
        });

        /// <summary>Detaches the currently assigned artwork from an album.</summary>
        api.MapDelete("/artwork/album/{albumId:long}", (long albumId) =>
        {
            using var db = AudioDatabase.OpenDefault();
            if (db.GetAlbumById(albumId) is null) return Results.NotFound();
            db.ClearArtworkFromAlbum(albumId);
            return Results.NoContent();
        });

        /// <summary>
        /// Serves the manually cached artist image by artist database ID.
        /// </summary>
        api.MapGet("/artwork/artist/{artistId:long}", (long artistId) =>
        {
            using var db = AudioDatabase.OpenDefault();
            var artist = db.GetArtistById(artistId);
            if (artist is null) return Results.NotFound();
            if (string.IsNullOrEmpty(artist.ImagePath) || !File.Exists(artist.ImagePath))
                return Results.NotFound();

            return Results.File(artist.ImagePath, GuessImageMimeType(artist.ImagePath), enableRangeProcessing: false);
        });

        /// <summary>
        /// Stores uploaded artist image bytes in the server-side image cache and marks the image as manual.
        /// </summary>
        api.MapPut("/artwork/artist/{artistId:long}", async (long artistId, HttpRequest request) =>
        {
            var data = await ReadImageUploadAsync(request);
            if (data.Length == 0) return Results.BadRequest(new { error = "Artist image data is required." });

            using var db = AudioDatabase.OpenDefault();
            if (db.GetArtistById(artistId) is null)
                return Results.NotFound();

            var path = await ArtistImageSearchService.SaveImageAsync(artistId, data, request.ContentType, request.HttpContext.RequestAborted);
            return db.UpdateArtistImage(artistId, path)
                ? Results.NoContent()
                : Results.NotFound();
        });

        /// <summary>Clears the cached image and manual-image marker for an artist.</summary>
        api.MapDelete("/artwork/artist/{artistId:long}", (long artistId) =>
        {
            using var db = AudioDatabase.OpenDefault();
            if (!db.ClearArtistImage(artistId))
                return Results.NotFound();
            ArtistImageSearchService.DeleteImage(artistId);
            return Results.NoContent();
        });

        /// <summary>
        /// Serves artwork for a track looked up by file path (encoded in <c>?p=</c>).
        /// </summary>
        api.MapGet("/artwork/track", (string p, int? size) =>
        {
            using var db = AudioDatabase.OpenDefault();
            var artworkPaths = db.GetArtworkPathsByTrackPath(p);
            if (artworkPaths is null) return Results.NotFound();

            var path = SelectExistingArtworkPath(artworkPaths, size);

            if (path is null) return Results.NotFound();
            return Results.File(path, GuessImageMimeType(path), enableRangeProcessing: false);
        });

        /// <summary>
        /// Serves artwork for a track looked up by its database ID.
        /// Use <c>?size=96</c> or <c>?size=320</c> for thumbnails; omit for the original.
        /// </summary>
        api.MapGet("/artwork/track/{trackId:long}", (long trackId, int? size) =>
        {
            using var db = AudioDatabase.OpenDefault();
            var track = db.GetTrackById(trackId);
            if (track is null) return Results.NotFound();

            var artworkPaths = db.GetArtworkPathsByTrackPath(track.Path);
            if (artworkPaths is null) return Results.NotFound();

            var path = SelectExistingArtworkPath(artworkPaths, size);
            if (path is null) return Results.NotFound();
            return Results.File(path, GuessImageMimeType(path), enableRangeProcessing: false);
        });
    }

    /// <summary>Maps audio stream routes separately from artwork and startup services.</summary>
    /// <param name="app">Endpoint builder for the authenticated middleware pipeline.</param>
    /// <param name="openDatabase">Optional factory; the indexed-track request owns and disposes its connection.</param>
    public static void MapAudioStreamEndpoints(this IEndpointRouteBuilder app, Func<AudioDatabase>? openDatabase = null)
    {
        openDatabase ??= AudioDatabase.OpenDefault;
        var api = app.MapGroup("/api");
        // --- Audio streaming -----------------------------------------------

        /// <summary>
        /// Streams the audio file for a track by database ID.
        /// Regular files support HTTP byte-range seeking.
        /// CUE virtual tracks are transcoded to FLAC on-the-fly via FFmpeg.
        /// An optional <c>format=opus|aac</c> with <c>bitrate</c> (kbps) requests a
        /// lossy transcode instead of the original stream.
        /// </summary>
        api.MapGet("/stream/{trackId:long}", async (
            long trackId,
            HttpContext ctx,
            ILoggerFactory loggerFactory,
            double? ss,
            string? format,
            int? bitrate) =>
        {
            var logger = loggerFactory.CreateLogger("Orynivo.Server.Stream");
            using var db = openDatabase();
            var track = db.GetTrackById(trackId);
            if (track is null) return Results.NotFound();

            StreamTranscodeOptions? transcode = null;
            if (!string.IsNullOrWhiteSpace(format) &&
                !StreamTranscodeOptions.TryParse(format, bitrate, out transcode))
            {
                return Results.BadRequest(new { error = "Unsupported transcode format or bitrate." });
            }

            return await BuildStreamResult(track.Path, track.SourcePath,
                track.SegmentStart, track.SegmentEnd, ctx, logger, ss, transcode);
        });

        // The separate representation keeps existing FLAC segment clients compatible.
        api.MapGet("/stream/{trackId:long}/dsf", async (long trackId, HttpContext ctx) =>
        {
            using var db = openDatabase();
            var track = db.GetTrackById(trackId);
            if (track is null)
                return Results.NotFound();

            if (!track.Path.StartsWith("cue://", StringComparison.OrdinalIgnoreCase) ||
                track.SourcePath is not { } source ||
                !string.Equals(Path.GetExtension(source), ".dsf", StringComparison.OrdinalIgnoreCase) ||
                track.SegmentStart is not double start)
                return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);

            try
            {
                var stream = await DsfSegmentStream.OpenAsync(
                    source, start, track.SegmentEnd, ctx.RequestAborted);
                return Results.File(stream, "audio/dsf", enableRangeProcessing: true);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return Results.NotFound();
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
            {
                return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
            }
        });

        /// <summary>
        /// Streams an audio file directly by absolute file path (encoded in the query string).
        /// Intended for queue items that may not yet be indexed.
        /// </summary>
        api.MapGet("/stream/path", async (
            string p,
            HttpContext ctx,
            ILoggerFactory loggerFactory) =>
        {
            var logger = loggerFactory.CreateLogger("Orynivo.Server.Stream");
            if (!File.Exists(p)) return Results.NotFound();
            return await BuildStreamResult(p, null, null, null, ctx, logger);
        });

    }

    private static async Task<IResult> BuildStreamResult(
        string trackPath,
        string? sourcePath,
        double? segmentStart,
        double? segmentEnd,
        HttpContext ctx,
        ILogger logger,
        double? seekSeconds = null,
        StreamTranscodeOptions? transcode = null)
    {
        var isVirtual = trackPath.StartsWith("cue://", StringComparison.OrdinalIgnoreCase) ||
                        trackPath.StartsWith("mka://", StringComparison.OrdinalIgnoreCase);

        // A requested lossy transcode applies to regular files and virtual segments alike.
        if (transcode is not null)
        {
            var transcodeSource = isVirtual && sourcePath is not null ? sourcePath : trackPath;
            if (!File.Exists(transcodeSource)) return Results.NotFound();

            return await TranscodeCueSegmentAsync(
                transcodeSource,
                (isVirtual ? segmentStart ?? 0 : 0) + (seekSeconds ?? 0),
                isVirtual ? segmentEnd : null,
                ctx,
                logger,
                transcode);
        }

        // Virtual CUE/MKA track: transcode the segment to FLAC via FFmpeg
        if (isVirtual && sourcePath is not null)
        {
            return await TranscodeCueSegmentAsync(
                sourcePath, (segmentStart ?? 0) + (seekSeconds ?? 0), segmentEnd, ctx, logger);
        }

        if (!File.Exists(trackPath)) return Results.NotFound();

        // Server-side seek: a remote client navigating within the track requests the
        // stream with ?ss=<seconds>. Seeking the local file and transcoding from that
        // offset is far faster than the client binary-searching a seektable-less file
        // over HTTP. The client then decodes the offset stream from position 0.
        if (seekSeconds is > 0)
        {
            SeekDiagnostics.Log(
                "server-stream",
                $"seek-request source={trackPath} ss={seekSeconds.Value:F3}s");
            return await TranscodeFromOffsetAsync(trackPath, seekSeconds.Value, ctx, logger);
        }

        // Regular file: serve with byte-range support
        var mime = GuessMimeType(trackPath);
        return Results.File(trackPath, mime, enableRangeProcessing: true);
    }

    /// <summary>
    /// Pipes the audio file re-encoded to FLAC from <paramref name="startSeconds"/> using a fast
    /// local input seek. Used for remote client seeking within a track.
    /// </summary>
    /// <param name="sourcePath">Local audio file path.</param>
    /// <param name="startSeconds">Seek offset in seconds.</param>
    /// <param name="ctx">HTTP context whose response body receives the stream.</param>
    /// <param name="logger">Logger for FFmpeg diagnostics.</param>
    /// <returns>An empty result after the FFmpeg output has been piped to the response.</returns>
    private static Task<IResult> TranscodeFromOffsetAsync(
        string sourcePath,
        double startSeconds,
        HttpContext ctx,
        ILogger logger)
        => TranscodeCueSegmentAsync(sourcePath, startSeconds, null, ctx, logger);

    private static string? SelectExistingArtworkPath(ArtworkPaths? artworkPaths, int? size)
    {
        if (artworkPaths is null)
            return null;

        string?[] candidates = size switch
        {
            96  => [artworkPaths.Thumb96Path, artworkPaths.OriginalPath, artworkPaths.Thumb320Path],
            320 => [artworkPaths.Thumb320Path, artworkPaths.OriginalPath, artworkPaths.Thumb96Path],
            _   => [artworkPaths.OriginalPath, artworkPaths.Thumb320Path, artworkPaths.Thumb96Path]
        };

        return candidates.FirstOrDefault(path => !string.IsNullOrEmpty(path) && File.Exists(path));
    }

    /// <summary>
    /// Pipes FFmpeg output for a CUE segment directly into the HTTP response body.
    /// Output format is FLAC (lossless, streamable).
    /// </summary>
    private static async Task<IResult> TranscodeCueSegmentAsync(
        string sourcePath,
        double startSeconds,
        double? endSeconds,
        HttpContext ctx,
        ILogger logger,
        StreamTranscodeOptions? transcode = null)
    {
        if (!File.Exists(sourcePath)) return Results.NotFound();

        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = transcode?.ContentType ?? "audio/flac";
        await ctx.Response.StartAsync(ctx.RequestAborted);

        var args = BuildFfmpegArgs(sourcePath, startSeconds, endSeconds, transcode);
        logger.LogDebug("FFmpeg transcode: {Args}", args);
        var stopwatch = Stopwatch.StartNew();
        var logSeekTranscode = startSeconds > 0;
        if (logSeekTranscode)
        {
            SeekDiagnostics.Log(
                "server-transcode",
                $"start source={sourcePath} start={startSeconds:F3}s end={(endSeconds.HasValue ? endSeconds.Value.ToString("F3", CultureInfo.InvariantCulture) : "none")} args={args}");
        }

        using var ffmpeg = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName               = "ffmpeg",
                Arguments              = args,
                WorkingDirectory       = FfmpegLocator.GetSafeWorkingDirectory(),
                RedirectStandardOutput = true,
                RedirectStandardError  = true,
                UseShellExecute        = false,
                CreateNoWindow         = true
            }
        };

        try
        {
            await TranscodeProcessRunner.PipeAsync(ffmpeg, ctx.Response.Body, ctx.RequestAborted);
            if (logSeekTranscode)
            {
                var stderr = await TryReadStandardErrorAsync(ffmpeg).ConfigureAwait(false);
                SeekDiagnostics.Log(
                    "server-transcode",
                    $"complete elapsedMs={stopwatch.ElapsedMilliseconds} exitCode={ffmpeg.ExitCode} stderr={stderr}");
            }
        }
        catch (OperationCanceledException)
        {
            // The process runner has already terminated and awaited the canceled child.

            if (logSeekTranscode)
            {
                var stderr = await TryReadStandardErrorAsync(ffmpeg).ConfigureAwait(false);
                SeekDiagnostics.Log(
                    "server-transcode",
                    $"canceled elapsedMs={stopwatch.ElapsedMilliseconds} stderr={stderr}");
            }
        }
        catch (Exception ex)
        {
            if (logSeekTranscode)
            {
                SeekDiagnostics.Log(
                    "server-transcode",
                    $"failed elapsedMs={stopwatch.ElapsedMilliseconds}",
                    ex);
            }
            logger.LogError(ex, "FFmpeg transcode failed for {Source}", sourcePath);
        }
        return Results.Empty;
    }

    private static async Task<byte[]> ReadImageUploadAsync(HttpRequest request)
    {
        const int maxImageBytes = 20 * 1024 * 1024;
        await using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, request.HttpContext.RequestAborted);
        return buffer.Length is 0 or > maxImageBytes
            ? []
            : buffer.ToArray();
    }

    private static string BuildFfmpegArgs(
        string source,
        double start,
        double? end,
        StreamTranscodeOptions? transcode = null)
    {
        var startArg = start > 0
            ? $"-ss {start.ToString("F6", CultureInfo.InvariantCulture)} "
            : string.Empty;

        var durationArg = string.Empty;
        if (end.HasValue && end.Value > start)
        {
            var duration = end.Value - start;
            durationArg = $"-t {duration.ToString("F6", CultureInfo.InvariantCulture)} ";
        }

        var output = transcode?.FfmpegOutputArguments ?? "-c:a flac -f flac";
        return $"-nostdin -hide_banner -loglevel error {startArg}-i \"{source}\" {durationArg}-map 0:a:0 -vn -sn -dn {output} pipe:1";
    }

    private static async Task<string> TryReadStandardErrorAsync(Process process)
    {
        try
        {
            if (!process.HasExited && !process.WaitForExit(500))
                return string.Empty;

            var stderr = await process.StandardError.ReadToEndAsync()
                .WaitAsync(TimeSpan.FromMilliseconds(500))
                .ConfigureAwait(false);
            stderr = stderr.ReplaceLineEndings(" ").Trim();
            return stderr.Length > 1000 ? stderr[..1000] : stderr;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string GuessMimeType(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".flac" => "audio/flac",
            ".mp3"  => "audio/mpeg",
            ".aac"  => "audio/aac",
            ".ogg"  => "audio/ogg",
            ".opus" => "audio/ogg",
            ".wav"  => "audio/wav",
            ".m4a"  => "audio/mp4",
            ".mka"  => "audio/x-matroska",
            ".aiff" or ".aif" => "audio/aiff",
            ".dsf"  => "audio/x-dsf",
            ".dff"  => "audio/x-dff",
            ".wv"   => "audio/x-wavpack",
            _       => "application/octet-stream"
        };

    private static string GuessImageMimeType(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
}
