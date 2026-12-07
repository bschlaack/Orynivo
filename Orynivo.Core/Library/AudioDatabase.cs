using System.IO;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Orynivo.Audio;

namespace Orynivo.Library;

/// <summary>Artist row joined from the <c>artists</c> table, including optional biography and image data.</summary>
public sealed record ArtistInfo(
    long Id,
    string Artist,
    bool IsFavorite,
    string? Biography,
    string? ImagePath,
    string? SourceUrl,
    string? ProfileLanguage,
    long? ProfileFetchedAt,
    bool ImageIsManual)
{
    /// <summary>Gets the stable MusicBrainz artist identifier when embedded metadata provided one.</summary>
    public string? MusicBrainzArtistId { get; init; }
}

/// <summary>Distinct album entry used by the album-grid and album-list views.</summary>
/// <param name="Id">Database album identifier.</param>
/// <param name="Album">Album title.</param>
/// <param name="DisplayArtist">Resolved album-artist display name.</param>
/// <param name="Year">Release year.</param>
/// <param name="ArtworkPath">Original or large artwork path.</param>
/// <param name="ThumbnailPath">Thumbnail artwork path.</param>
/// <param name="IsFavorite">Whether the album is a favorite.</param>
/// <param name="ArtistId">Database album-artist identifier.</param>
/// <param name="AddedAt">Unix timestamp of the newest library addition associated with the album.</param>
public sealed record AlbumInfo(
    long Id,
    string Album,
    string? DisplayArtist,
    int? Year,
    string? ArtworkPath,
    string? ThumbnailPath,
    bool IsFavorite,
    long? ArtistId = null,
    long AddedAt = 0);

/// <summary>Lightweight track row for list and search tables; omits artwork and lyrics payloads.</summary>
/// <param name="Path">Absolute audio-file path.</param>
/// <param name="FileName">File name including extension.</param>
/// <param name="Title">Track title.</param>
/// <param name="Artist">Primary artist.</param>
/// <param name="Album">Album title.</param>
/// <param name="AlbumArtist">Album artist.</param>
/// <param name="Genre">Genre text.</param>
/// <param name="Format">Container format.</param>
/// <param name="Bitrate">Encoded bitrate in kbps.</param>
/// <param name="Duration">Duration in seconds.</param>
/// <param name="SortTitle">Title used for sorting.</param>
/// <param name="Id">Database track identifier.</param>
/// <param name="IsFavorite">Whether the track is marked as a favorite.</param>
/// <param name="Year">Release year.</param>
/// <param name="TrackNumber">Track number.</param>
/// <param name="TrackTotal">Total number of tracks.</param>
/// <param name="DiscNumber">Disc number.</param>
/// <param name="DiscTotal">Total number of discs.</param>
/// <param name="SampleRate">Source sample rate in Hz.</param>
/// <param name="BitDepth">Source bit depth.</param>
/// <param name="Channels">Source channel count.</param>
/// <param name="Composer">Composer text.</param>
/// <param name="Bpm">Beats per minute.</param>
/// <param name="FileSize">File size in bytes.</param>
/// <param name="AddedAt">Library-added timestamp in Unix seconds.</param>
/// <param name="ReplayGainTrack">Track ReplayGain value.</param>
/// <param name="ReplayGainAlbum">Album ReplayGain value.</param>
/// <param name="ArtistId">Database identifier of the primary artist, or <see langword="null"/>.</param>
/// <param name="AlbumId">Database identifier of the album, or <see langword="null"/>.</param>
/// <param name="UserRating">Personal zero-to-five-star rating.</param>
/// <param name="MusicBrainzRating">MusicBrainz community rating on a zero-to-five scale.</param>
/// <param name="MusicBrainzRatingVotes">Number of contributing MusicBrainz votes.</param>
/// <param name="MusicBrainzTrackId">MusicBrainz recording identifier.</param>
/// <param name="MusicBrainzRatingFetchedAt">Unix timestamp of the latest MusicBrainz rating lookup.</param>
/// <param name="MusicBrainzGenres">JSON array of supplemental MusicBrainz genres.</param>
/// <param name="MusicBrainzTags">JSON array of supplemental positively voted MusicBrainz tags.</param>
public sealed record TrackListInfo(
    string Path,
    string FileName,
    string? Title,
    string? Artist,
    string? Album,
    string? AlbumArtist,
    string? Genre,
    string? Format,
    int? Bitrate,
    double? Duration,
    string? SortTitle,
    long Id,
    bool IsFavorite,
    int? Year,
    int? TrackNumber,
    int? TrackTotal,
    int? DiscNumber,
    int? DiscTotal,
    int? SampleRate,
    int? BitDepth,
    int? Channels,
    string? Composer,
    int? Bpm,
    long? FileSize,
    long AddedAt,
    string? ReplayGainTrack,
    string? ReplayGainAlbum,
    long? ArtistId = null,
    long? AlbumId = null,
    int UserRating = 0,
    double? MusicBrainzRating = null,
    int? MusicBrainzRatingVotes = null,
    string? MusicBrainzTrackId = null,
    long? MusicBrainzRatingFetchedAt = null,
    string? MusicBrainzGenres = null,
    string? MusicBrainzTags = null,
    string? CamelotKey = null);

/// <summary>Minimal track row for filter/facet building; carries only classification fields.</summary>
/// <param name="Id">Track database identifier.</param>
/// <param name="IsFavorite">Whether the track is marked as a favourite.</param>
/// <param name="Genre">Stored genre text.</param>
/// <param name="Format">Lowercase container format.</param>
/// <param name="Bitrate">Encoded bitrate in kbps.</param>
/// <param name="SourceKey">Stable source key, currently <c>local</c> for database rows.</param>
/// <param name="AlbumId">Provider-local album identifier, when assigned.</param>
/// <param name="UserRating">Personal zero-to-five-star rating.</param>
/// <param name="MusicBrainzRating">MusicBrainz community rating on a zero-to-five scale.</param>
/// <param name="MusicBrainzRatingVotes">Number of contributing MusicBrainz votes.</param>
/// <param name="CamelotKey">Cached Camelot wheel label such as <c>8A</c>, when a key was estimated.</param>
public sealed record TrackFacetInfo(
    long Id,
    bool IsFavorite,
    string? Genre,
    string? Format,
    int? Bitrate,
    string SourceKey = "local",
    long? AlbumId = null,
    int UserRating = 0,
    double? MusicBrainzRating = null,
    int? MusicBrainzRatingVotes = null,
    string? CamelotKey = null);

/// <summary>Personal and cached MusicBrainz rating metadata for one track.</summary>
/// <param name="TrackId">Database track identifier.</param>
/// <param name="UserRating">Personal zero-to-five-star rating.</param>
/// <param name="MusicBrainzTrackId">MusicBrainz recording identifier.</param>
/// <param name="MusicBrainzRating">MusicBrainz community rating on a zero-to-five scale.</param>
/// <param name="MusicBrainzRatingVotes">Number of contributing MusicBrainz votes.</param>
/// <param name="MusicBrainzRatingFetchedAt">Unix timestamp of the latest MusicBrainz lookup.</param>
public sealed record TrackRatingInfo(
    long TrackId,
    int UserRating,
    string? MusicBrainzTrackId,
    double? MusicBrainzRating,
    int? MusicBrainzRatingVotes,
    long? MusicBrainzRatingFetchedAt);

/// <summary>Compact metadata and playback-history values used to resolve smart playlists.</summary>
/// <param name="Id">Track database identifier.</param>
/// <param name="IsFavorite">Whether the track is marked as a favourite.</param>
/// <param name="Genre">Stored genre text.</param>
/// <param name="Format">Lowercase container format.</param>
/// <param name="Bitrate">Encoded bitrate in kbps.</param>
/// <param name="Year">Release year.</param>
/// <param name="Artist">Primary artist name.</param>
/// <param name="Album">Album title.</param>
/// <param name="Duration">Track duration in seconds.</param>
/// <param name="AddedAt">Library-add timestamp in Unix seconds.</param>
/// <param name="PlayCount">Number of recorded local-track playback sessions.</param>
/// <param name="LastPlayedAt">Most recent playback timestamp in Unix seconds.</param>
/// <param name="SortTitle">Resolved title used for alphabetical ordering.</param>
/// <param name="SourceKey">Stable source key used by source-aware smart playlists.</param>
/// <param name="AlbumId">Database identifier of the owning album, or <see langword="null"/>.</param>
public sealed record SmartPlaylistTrackInfo(
    long Id,
    bool IsFavorite,
    string? Genre,
    string? Format,
    int? Bitrate,
    int? Year,
    string? Artist,
    string? Album,
    double? Duration,
    long AddedAt,
    int PlayCount,
    long? LastPlayedAt,
    string SortTitle,
    string SourceKey = "local",
    long? AlbumId = null);

/// <summary>File-system paths for the three artwork variants stored per album (original, 96-px thumb, 320-px thumb).</summary>
public sealed record ArtworkPaths(string? OriginalPath, string? Thumb96Path, string? Thumb320Path);

/// <summary>Minimal track row for list-based views that do not need cover art or lyrics text.</summary>
public sealed record TrackLite(
    string  Path,
    string  SourcePath,
    string  FileName,
    string? Title,
    int?    DiscNumber,
    int?    TrackNumber)
{
    /// <summary>Returns <see cref="Title"/> when set, otherwise falls back to <see cref="FileName"/>.</summary>
    public string DisplayName => Title ?? FileName;
}

/// <summary>Album summary entry used by the dashboard's Recently Added widget.</summary>
/// <param name="Id">Database album identifier.</param>
/// <param name="Title">Album title.</param>
/// <param name="Artist">Display artist name.</param>
/// <param name="ThumbPath">Local 96-px thumbnail path, or <see langword="null"/> when no artwork exists.</param>
/// <param name="ArtistId">Database album-artist identifier, or <see langword="null"/>.</param>
/// <param name="AddedAt">Unix timestamp of the most recently added track in the album.</param>
/// <param name="IsFavorite">Whether the album is flagged as a favorite.</param>
/// <param name="ArtworkPath">Local 320-px thumbnail path for a crisp artwork card, or <see langword="null"/>.</param>
public sealed record RecentAlbumInfo(long Id, string Title, string Artist, string? ThumbPath, long? ArtistId = null, long AddedAt = 0, bool IsFavorite = false, string? ArtworkPath = null);

/// <summary>Compact album metadata used for history-based dashboard recommendations.</summary>
/// <param name="Id">Database album identifier.</param>
/// <param name="Title">Album title.</param>
/// <param name="Artist">Album-artist display name.</param>
/// <param name="ArtistId">Database album-artist identifier, or <see langword="null"/>.</param>
/// <param name="Genres">Distinct semicolon-separated track genres.</param>
/// <param name="AverageBpm">Average positive track BPM, or <see langword="null"/>.</param>
/// <param name="ArtworkPath">Local 320-px artwork path, or <see langword="null"/>.</param>
/// <param name="IsFavorite">Whether the album is a favorite.</param>
public sealed record RecommendationAlbumInfo(
    long Id,
    string Title,
    string Artist,
    long? ArtistId,
    string? Genres,
    double? AverageBpm,
    string? ArtworkPath,
    bool IsFavorite);

/// <summary>Album identity observed in playback history.</summary>
/// <param name="Album">Album title.</param>
/// <param name="Artist">Artist display name.</param>
public sealed record PlayedAlbumIdentity(string Album, string Artist);

/// <summary>Compact physical-track metadata used to detect and repair inconsistent album folders.</summary>
/// <param name="Id">Database track identifier.</param>
/// <param name="Path">Stable library path.</param>
/// <param name="SourcePath">Physical audio source path.</param>
/// <param name="Title">Current library title.</param>
/// <param name="Artist">Current primary artist.</param>
/// <param name="Album">Current album title.</param>
/// <param name="AlbumArtist">Current album artist.</param>
/// <param name="Duration">Duration in seconds.</param>
/// <param name="TrackNumber">Current track number.</param>
/// <param name="DiscNumber">Current disc number.</param>
/// <param name="ReplayGainTrack">Current track ReplayGain value.</param>
/// <param name="MusicBrainzTrackId">MusicBrainz recording identifier.</param>
/// <param name="TrackTotal">Declared track total for the disc.</param>
/// <param name="DiscTotal">Declared total number of discs.</param>
/// <param name="HasAlbumArtwork">Whether the assigned album has cached artwork.</param>
/// <param name="ArtistImagePath">Cached album-artist image path, when assigned.</param>
/// <param name="AcoustIdFingerprint">Chromaprint/AcoustID fingerprint, when available.</param>
/// <param name="FileSize">Physical source size in bytes, when known.</param>
public sealed record MetadataRepairTrack(
    long Id,
    string Path,
    string SourcePath,
    string? Title,
    string? Artist,
    string? Album,
    string? AlbumArtist,
    double? Duration,
    int? TrackNumber,
    int? DiscNumber,
    string? ReplayGainTrack = null,
    string? MusicBrainzTrackId = null,
    int? TrackTotal = null,
    int? DiscTotal = null,
    bool HasAlbumArtwork = false,
    string? ArtistImagePath = null,
    string? AcoustIdFingerprint = null,
    long? FileSize = null)
{
    /// <summary>Gets the physical source file name for identifying tracks with missing title tags.</summary>
    public string FileName => System.IO.Path.GetFileName(SourcePath);
}

/// <summary>Library-only metadata values that survive subsequent media-file scans.</summary>
/// <param name="Path">Stable library path.</param>
/// <param name="Title">Replacement track title.</param>
/// <param name="Artist">Replacement track artist.</param>
/// <param name="AlbumArtist">Replacement album artist.</param>
/// <param name="Album">Replacement album title.</param>
/// <param name="TrackNumber">Replacement track number.</param>
/// <param name="TrackTotal">Replacement track total.</param>
/// <param name="DiscNumber">Replacement disc number.</param>
/// <param name="DiscTotal">Replacement disc total.</param>
/// <param name="MusicBrainzTrackId">MusicBrainz recording identifier.</param>
/// <param name="MusicBrainzReleaseId">MusicBrainz release identifier.</param>
/// <param name="MusicBrainzArtistId">MusicBrainz primary-artist identifier.</param>
public sealed record TrackMetadataOverride(
    string Path,
    string? Title,
    string? Artist,
    string? AlbumArtist,
    string? Album,
    int? TrackNumber,
    int? TrackTotal,
    int? DiscNumber,
    int? DiscTotal,
    string? MusicBrainzTrackId,
    string? MusicBrainzReleaseId,
    string? MusicBrainzArtistId);

/// <summary>Compact library counters displayed in the dashboard hero.</summary>
public sealed record DashboardLibrarySummary(int AlbumCount, int TrackCount, int ArtistCount, int FavoriteCount);

/// <summary>Aggregated listening data for a single calendar day.</summary>
public sealed record CalendarDayData(int Day, double TotalSeconds, IReadOnlyList<string> TopGenres);

/// <summary>Single row from the listening-history log, enriched with track and artist display fields.</summary>
public sealed record DailyHistoryEntry(
    long Id,
    long? TrackId,
    string Path,
    DateTime StartedAt,
    double ListenedSeconds,
    double? DurationSeconds,
    string MediaType,
    string Title,
    string? Artist,
    string? Album,
    long? ArtistId,
    long? AlbumId,
    string? ExternalId);

/// <summary>Portable playback-history row used for profile synchronization.</summary>
public sealed record SyncedPlaybackHistoryEntry(
    string SyncId,
    string Path,
    long StartedAtUnix,
    double PositionSeconds,
    double? DurationSeconds,
    string MediaType,
    string? Title,
    string? Subtitle,
    string? Album,
    string? ExternalId,
    string? Genre);

/// <summary>Aggregated listening statistics for a single album across every playback source.</summary>
/// <param name="Title">Album display title.</param>
/// <param name="Artist">Album artist display name.</param>
/// <param name="Seconds">Total listened seconds in the requested period.</param>
/// <param name="LocalAlbumId">Local album identifier when a local library album matched, otherwise <see langword="null"/>.</param>
/// <param name="LocalArtistId">Local album-artist identifier when known, otherwise <see langword="null"/>.</param>
/// <param name="ThumbPath">Local artwork thumbnail path when available, otherwise <see langword="null"/>.</param>
/// <param name="ExternalId">Representative playback-history external identifier for remote/Plex resolution, or <see langword="null"/>.</param>
/// <param name="Path">Representative playback path for remote/Plex resolution, or <see langword="null"/>.</param>
public sealed record TopAlbumStat(
    string Title,
    string Artist,
    double Seconds,
    long? LocalAlbumId,
    long? LocalArtistId,
    string? ThumbPath,
    string? ExternalId,
    string? Path);

/// <summary>Aggregated listening statistics for a single artist across every playback source.</summary>
/// <param name="Name">Artist display name.</param>
/// <param name="Seconds">Total listened seconds in the requested period.</param>
/// <param name="LocalArtistId">Local artist identifier when a local library artist matched, otherwise <see langword="null"/>.</param>
/// <param name="ExternalId">Representative playback-history external identifier for remote/Plex resolution, or <see langword="null"/>.</param>
/// <param name="Path">Representative playback path for remote/Plex resolution, or <see langword="null"/>.</param>
public sealed record TopArtistStat(
    string Name,
    double Seconds,
    long? LocalArtistId,
    string? ExternalId,
    string? Path);

/// <summary>Aggregated listening statistics for one calendar year.</summary>
/// <param name="Year">Calendar year the statistics describe.</param>
/// <param name="TotalListeningSeconds">Total listened seconds inside the year.</param>
/// <param name="ActiveDays">Number of local calendar days with recorded listening.</param>
/// <param name="MonthlySeconds">Twelve entries from January through December.</param>
/// <param name="TopGenres">Leading genres with their listened seconds.</param>
/// <param name="TopAlbums">Leading albums with their listened seconds.</param>
/// <param name="TopArtists">Leading artists with their listened seconds.</param>
public sealed record YearInReviewSummary(
    int Year,
    double TotalListeningSeconds,
    int ActiveDays,
    IReadOnlyList<double> MonthlySeconds,
    IReadOnlyList<(string Genre, double Seconds)> TopGenres,
    IReadOnlyList<TopAlbumStat> TopAlbums,
    IReadOnlyList<TopArtistStat> TopArtists);

/// <summary>Result returned after an artist-name normalisation run.</summary>
public sealed record ArtistNormalizationResult(int MergedArtists, int UpdatedTracks);

/// <summary>Result returned after renaming or merging an artist.</summary>
public sealed record ArtistRenameResult(long ArtistId, string ArtistName, bool Merged);

/// <summary>Persisted playback queue state loaded from the library database.</summary>
/// <param name="Paths">Queue paths in playback order.</param>
/// <param name="CurrentIndex">Zero-based current queue index, or <c>-1</c> when no current item is stored.</param>
public sealed record PlaybackQueueSnapshot(IReadOnlyList<string> Paths, int CurrentIndex);

/// <summary>
/// Manages the SQLite audio library database. One instance per application lifetime.
/// The database file is stored at <c>%LOCALAPPDATA%\Orynivo\library.db</c>.
/// </summary>
public sealed class AudioDatabase : IDisposable
{
    // Async-local context keeps concurrent server requests isolated while the
    // desktop application can continue to switch one process-wide profile.
    private static readonly AsyncLocal<string?> ActiveProfileContext = new();
    private static readonly ConcurrentDictionary<string, Lazy<bool>> InitializedSchemas =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly SqliteConnection _conn;
    private Dictionary<string, (long Id, string Name)>? _artistsByComparisonKey;
    private Dictionary<long, string>? _artistNamesById;
    private Dictionary<string, string>? _trackTitleOverrides;
    private Dictionary<string, string>? _trackGenreOverrides;
    private Dictionary<string, TrackMetadataOverride>? _trackMetadataOverrides;

    /// <summary>Gets the profile identifier used for newly recorded personal state.</summary>
    public static string ActiveProfileId => ActiveProfileContext.Value ?? "standard";

    /// <summary>Changes the profile context used by personal playback-history operations.</summary>
    /// <param name="profileId">Stable profile identifier, or <see langword="null"/> to use <c>standard</c>.</param>
    public static void SetActiveProfile(string? profileId)
    {
        var normalized = string.IsNullOrWhiteSpace(profileId) ? "standard" : profileId.Trim();
        ActiveProfileContext.Value = normalized;
    }

    /// <summary>Checks for personal state in the legacy shared library columns.</summary>
    /// <returns><see langword="true"/> if any legacy favorite or track rating can be migrated.</returns>
    internal bool HasLegacyPersonalData()
    {
        using var command = _conn.CreateCommand();
        command.CommandText = """
            SELECT EXISTS(
                SELECT 1 FROM tracks WHERE is_favorite != 0 OR user_rating != 0
                UNION ALL
                SELECT 1 FROM artists WHERE is_favorite != 0
                UNION ALL
                SELECT 1 FROM albums WHERE is_favorite != 0
            );
            """;
        return (long)command.ExecuteScalar()! != 0;
    }

    /// <summary>Migrates legacy global favorites and track ratings into a named profile once.</summary>
    /// <param name="profileId">Destination profile identifier.</param>
    public static void MigrateLegacyFavoritesToProfile(string profileId)
    {
        using var db = OpenDefault();
        using var command = db._conn.CreateCommand();
        command.CommandText = """
            INSERT INTO profile_track_state(profile_id, track_id, is_favorite, user_rating)
            SELECT $profile, id, is_favorite, user_rating
            FROM tracks
            WHERE is_favorite != 0 OR user_rating != 0
            ON CONFLICT(profile_id, track_id) DO NOTHING;
            INSERT INTO profile_artist_state(profile_id, artist_id, is_favorite)
            SELECT $profile, id, is_favorite FROM artists WHERE is_favorite != 0
            ON CONFLICT(profile_id, artist_id) DO NOTHING;
            INSERT INTO profile_album_state(profile_id, album_id, is_favorite)
            SELECT $profile, id, is_favorite FROM albums WHERE is_favorite != 0
            ON CONFLICT(profile_id, album_id) DO NOTHING;
            """;
        Add(command, "$profile", string.IsNullOrWhiteSpace(profileId) ? "standard" : profileId.Trim());
        command.ExecuteNonQuery();
    }

    /// <summary>Copies profile-scoped personal state, including playback history, to another profile.</summary>
    /// <param name="sourceProfileId">Source profile identifier.</param>
    /// <param name="targetProfileId">Destination profile identifier.</param>
    public static void CopyProfileTrackState(string sourceProfileId, string targetProfileId)
    {
        using var db = OpenDefault();
        using var command = db._conn.CreateCommand();
        command.CommandText = """
            INSERT INTO profile_track_state(profile_id, track_id, is_favorite, user_rating)
            SELECT $target, track_id, is_favorite, user_rating
            FROM profile_track_state
            WHERE profile_id = $source
            ON CONFLICT(profile_id, track_id) DO UPDATE SET
                is_favorite = excluded.is_favorite,
                user_rating = excluded.user_rating;
            INSERT INTO profile_artist_state(profile_id, artist_id, is_favorite)
            SELECT $target, artist_id, is_favorite FROM profile_artist_state WHERE profile_id = $source
            ON CONFLICT(profile_id, artist_id) DO UPDATE SET is_favorite = excluded.is_favorite;
            INSERT INTO profile_album_state(profile_id, album_id, is_favorite)
            SELECT $target, album_id, is_favorite FROM profile_album_state WHERE profile_id = $source
            ON CONFLICT(profile_id, album_id) DO UPDATE SET is_favorite = excluded.is_favorite;
            INSERT INTO play_history (
                profile_id, track_id, path, started_at, ended_at, position_seconds,
                duration_seconds, completed, media_type, title, subtitle, album,
                external_id, genre)
            SELECT $target, track_id, path, started_at, ended_at, position_seconds,
                   duration_seconds, completed, media_type, title, subtitle, album,
                   external_id, genre
            FROM play_history
            WHERE profile_id = $source;
            """;
        Add(command, "$source", sourceProfileId);
        Add(command, "$target", targetProfileId);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Opens (or creates) the SQLite database at <paramref name="dbPath"/>,
    /// applies connection pragmas, and ensures the schema is up to date.
    /// </summary>
    /// <param name="dbPath">Absolute path to the <c>.db</c> file.</param>
    public AudioDatabase(string dbPath)
    {
        var fullPath = System.IO.Path.GetFullPath(dbPath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        if (!File.Exists(fullPath))
            InitializedSchemas.TryRemove(fullPath, out _);
        _conn = new SqliteConnection($"Data Source={fullPath}");
        using (Orynivo.StartupDiagnostics.Time("AudioDatabase: SQLite open"))
            _conn.Open();
        using (Orynivo.StartupDiagnostics.Time("AudioDatabase: ApplyPragmas"))
            ApplyPragmas();
        var schemaInitializer = InitializedSchemas.GetOrAdd(
            fullPath,
            _ => new Lazy<bool>(() =>
            {
                using (Orynivo.StartupDiagnostics.Time("AudioDatabase: EnsureSchema"))
                    EnsureSchema();
                return true;
            }, LazyThreadSafetyMode.ExecutionAndPublication));
        try
        {
            _ = schemaInitializer.Value;
        }
        catch
        {
            InitializedSchemas.TryRemove(
                new KeyValuePair<string, Lazy<bool>>(fullPath, schemaInitializer));
            throw;
        }
    }

    // ------------------------------------------------------------------
    // Öffentliche Factory für den Standard-Speicherort
    // ------------------------------------------------------------------

    /// <summary>Opens the database at the default data path (<c>%LOCALAPPDATA%\Orynivo\library.db</c>).</summary>
    public static AudioDatabase OpenDefault()
    {
        var path = AppPaths.GetDataPath("library.db");
        return new AudioDatabase(path);
    }

    private void MigrateLegacyCachePaths()
    {
        const string migrationKey = "cache_paths_orynivo_v1";
        if (string.Equals(GetMeta(migrationKey), "done", StringComparison.Ordinal))
            return;

        if (!string.Equals(AppPaths.LegacyDataRoot, AppPaths.DataRoot, StringComparison.OrdinalIgnoreCase))
        {
            using var transaction = _conn.BeginTransaction();
            foreach (var (table, column) in new[]
            {
                ("artworks", "original_path"),
                ("artworks", "thumb_96_path"),
                ("artworks", "thumb_320_path"),
                ("artists", "image_path")
            })
            {
                using var command = _conn.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = $"""
                    UPDATE {table}
                    SET {column} = REPLACE({column}, $legacyRoot, $dataRoot)
                    WHERE {column} LIKE $legacyPrefix;
                    """;
                command.Parameters.AddWithValue("$legacyRoot", AppPaths.LegacyDataRoot);
                command.Parameters.AddWithValue("$dataRoot", AppPaths.DataRoot);
                command.Parameters.AddWithValue(
                    "$legacyPrefix",
                    AppPaths.LegacyDataRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar + "%");
                command.ExecuteNonQuery();
            }
            transaction.Commit();
        }

        SetMeta(migrationKey, "done");
    }

    // ------------------------------------------------------------------
    // Einfügen / Aktualisieren
    // ------------------------------------------------------------------

    /// <summary>
    /// Inserts or updates a track and its associated artist, album, and artwork records in a single transaction.
    /// Artist and album artist names are normalised before being written.
    /// </summary>
    /// <param name="track">The track record to upsert.</param>
    public void Upsert(TrackRecord track)
    {
        if (GetTrackMetadataOverrides().TryGetValue(track.Path, out var metadataOverride))
            ApplyTrackMetadataOverride(track, metadataOverride);
        if (GetTrackTitleOverrides().TryGetValue(track.Path, out var titleOverride))
            track.Title = titleOverride;
        if (GetTrackGenreOverrides().TryGetValue(track.Path, out var genreOverride))
            track.Genre = genreOverride;
        track.Title = TrimToNull(track.Title);
        track.SortTitle = TrimToNull(track.SortTitle);
        track.Artist = ArtistNameNormalizer.NormalizeDisplayName(track.Artist);
        track.AlbumArtistInferred |= string.IsNullOrWhiteSpace(track.AlbumArtist);
        track.AlbumArtist = ArtistNameNormalizer.NormalizeDisplayName(track.AlbumArtist ?? track.Artist);
        using var tx = _conn.BeginTransaction();
        try
        {
            var previousAlbumState = GetTrackAlbumPresentationState(track.Path, tx);
            var artistId  = EnsureArtist(track.Artist, track.MusicBrainzArtistId, tx);
            track.Artist = GetCanonicalArtistName(artistId, track.Artist);
            var albumArtistName = GetFirstArtist(track.AlbumArtist ?? track.Artist);
            var albumArtistMusicBrainzId =
                ArtistNameNormalizer.CreateComparisonKey(albumArtistName) ==
                ArtistNameNormalizer.CreateComparisonKey(track.Artist)
                    ? track.MusicBrainzArtistId
                    : null;
            var albumArtistId = EnsureArtist(albumArtistName, albumArtistMusicBrainzId, tx);
            track.AlbumArtist = GetCanonicalArtistName(albumArtistId, track.AlbumArtist ?? track.Artist);
            var artworkId = EnsureArtwork(track.CoverData, track.CoverMimeType, tx);
            var physicalAlbumDirectory = GetPhysicalAlbumDirectory(track.SourcePath ?? track.Path);
            var albumId = EnsureAlbum(
                track.Album,
                track.AlbumArtist ?? track.Artist,
                track.Year,
                artworkId,
                physicalAlbumDirectory,
                tx);
            PreserveAlbumPresentationState(albumId, physicalAlbumDirectory, previousAlbumState, tx);

            using var cmd = _conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
            INSERT INTO tracks (
                path, source_path, cue_path, segment_start, segment_end,
                file_name, file_size, modified_at, added_at,
                format, duration, sample_rate, bit_depth, channels,
                bitrate, is_lossless, is_dsd, dsd_rate,
                title, sort_title, artist, sort_artist,
                album_artist, sort_album_artist, album, sort_album,
                genre, year, date, track_number, track_total,
                disc_number, disc_total, composer, conductor,
                lyricist, lyrics, comment, copyright, publisher,
                encoded_by, encoding_settings, bpm, compilation,
                isrc, language, mood,
                replay_gain_track, replay_gain_album,
                musicbrainz_track_id, musicbrainz_release_id,
                musicbrainz_artist_id, acoustid_fingerprint, album_artist_inferred,
                has_cover, cover_mime_type, cover_data,
                artist_id, album_id
            ) VALUES (
                $path, $source_path, $cue_path, $segment_start, $segment_end,
                $file_name, $file_size, $modified_at, $added_at,
                $format, $duration, $sample_rate, $bit_depth, $channels,
                $bitrate, $is_lossless, $is_dsd, $dsd_rate,
                $title, $sort_title, $artist, $sort_artist,
                $album_artist, $sort_album_artist, $album, $sort_album,
                $genre, $year, $date, $track_number, $track_total,
                $disc_number, $disc_total, $composer, $conductor,
                $lyricist, $lyrics, $comment, $copyright, $publisher,
                $encoded_by, $encoding_settings, $bpm, $compilation,
                $isrc, $language, $mood,
                $replay_gain_track, $replay_gain_album,
                $musicbrainz_track_id, $musicbrainz_release_id,
                $musicbrainz_artist_id, $acoustid_fingerprint, $album_artist_inferred,
                $has_cover, $cover_mime_type, $cover_data,
                $artist_id, $album_id
            )
            ON CONFLICT(path) DO UPDATE SET
                source_path         = excluded.source_path,
                cue_path            = excluded.cue_path,
                segment_start       = excluded.segment_start,
                segment_end         = excluded.segment_end,
                file_name           = excluded.file_name,
                file_size           = excluded.file_size,
                modified_at         = excluded.modified_at,
                format              = excluded.format,
                duration            = excluded.duration,
                sample_rate         = excluded.sample_rate,
                bit_depth           = excluded.bit_depth,
                channels            = excluded.channels,
                bitrate             = excluded.bitrate,
                is_lossless         = excluded.is_lossless,
                is_dsd              = excluded.is_dsd,
                dsd_rate            = excluded.dsd_rate,
                title               = excluded.title,
                sort_title          = excluded.sort_title,
                artist              = excluded.artist,
                sort_artist         = excluded.sort_artist,
                album_artist        = excluded.album_artist,
                sort_album_artist   = excluded.sort_album_artist,
                album               = excluded.album,
                sort_album          = excluded.sort_album,
                genre               = excluded.genre,
                year                = excluded.year,
                date                = excluded.date,
                track_number        = excluded.track_number,
                track_total         = excluded.track_total,
                disc_number         = excluded.disc_number,
                disc_total          = excluded.disc_total,
                composer            = excluded.composer,
                conductor           = excluded.conductor,
                lyricist            = excluded.lyricist,
                lyrics              = excluded.lyrics,
                comment             = excluded.comment,
                copyright           = excluded.copyright,
                publisher           = excluded.publisher,
                encoded_by          = excluded.encoded_by,
                encoding_settings   = excluded.encoding_settings,
                bpm                 = excluded.bpm,
                compilation         = excluded.compilation,
                isrc                = excluded.isrc,
                language            = excluded.language,
                mood                = excluded.mood,
                replay_gain_track   = excluded.replay_gain_track,
                replay_gain_album   = excluded.replay_gain_album,
                musicbrainz_track_id    = COALESCE(excluded.musicbrainz_track_id, tracks.musicbrainz_track_id),
                musicbrainz_release_id  = excluded.musicbrainz_release_id,
                musicbrainz_artist_id   = excluded.musicbrainz_artist_id,
                acoustid_fingerprint    = excluded.acoustid_fingerprint,
                album_artist_inferred   = excluded.album_artist_inferred,
                has_cover           = excluded.has_cover,
                cover_mime_type     = excluded.cover_mime_type,
                cover_data          = excluded.cover_data,
                artist_id           = excluded.artist_id,
                album_id            = excluded.album_id;
            """;

            BindTrack(cmd, track);
            Add(cmd, "$artist_id", artistId);
            Add(cmd, "$album_id", albumId);
            cmd.ExecuteNonQuery();
            tx.Commit();
        }
        catch
        {
            ClearArtistIdentityCache();
            throw;
        }
    }

    /// <summary>
    /// Stores or removes a library-only title override for a track without changing the media file.
    /// Stored overrides are reapplied whenever a later scan upserts the same stable track path.
    /// </summary>
    /// <param name="path">Stable local or virtual track path.</param>
    /// <param name="title">Replacement title, or <see langword="null"/> to remove the override.</param>
    public void SetTrackTitleOverride(string path, string? title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        title = TrimToNull(title);
        using var tx = _conn.BeginTransaction();
        using (var command = _conn.CreateCommand())
        {
            command.Transaction = tx;
            if (title is null)
            {
                command.CommandText = "DELETE FROM track_title_overrides WHERE path = $path;";
            }
            else
            {
                command.CommandText = """
                    INSERT INTO track_title_overrides(path, title)
                    VALUES ($path, $title)
                    ON CONFLICT(path) DO UPDATE SET title = excluded.title;
                    """;
                Add(command, "$title", title);
            }
            Add(command, "$path", path);
            command.ExecuteNonQuery();
        }

        if (title is not null)
        {
            using var command = _conn.CreateCommand();
            command.Transaction = tx;
            command.CommandText = "UPDATE tracks SET title = $title, sort_title = NULL WHERE path = $path;";
            Add(command, "$title", title);
            Add(command, "$path", path);
            command.ExecuteNonQuery();
        }
        tx.Commit();

        var overrides = GetTrackTitleOverrides();
        if (title is null)
            overrides.Remove(path);
        else
            overrides[path] = title;
    }

    /// <summary>
    /// Returns the library-only genre overrides keyed by stable track path. They
    /// are reapplied by every <see cref="Upsert"/> so a scan cannot restore the
    /// embedded genre, and source media files are never modified.
    /// </summary>
    /// <returns>Path to genre overrides.</returns>
    private Dictionary<string, string> GetTrackGenreOverrides()
    {
        if (_trackGenreOverrides is not null)
            return _trackGenreOverrides;

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var command = _conn.CreateCommand();
        command.CommandText = "SELECT path, genre FROM track_genre_overrides;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            result[reader.GetString(0)] = reader.GetString(1);
        _trackGenreOverrides = result;
        return result;
    }

    private Dictionary<string, string> GetTrackTitleOverrides()
    {
        if (_trackTitleOverrides is not null)
            return _trackTitleOverrides;

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var command = _conn.CreateCommand();
        command.CommandText = "SELECT path, title FROM track_title_overrides;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            result[reader.GetString(0)] = reader.GetString(1);
        _trackTitleOverrides = result;
        return result;
    }

    // ------------------------------------------------------------------
    // Lesen
    // ------------------------------------------------------------------

    public TrackRecord? GetByPath(string path)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM tracks WHERE path = $path LIMIT 1;";
        cmd.Parameters.AddWithValue("$path", path);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapRow(reader) : null;
    }

    /// <summary>
    /// Returns the full <see cref="TrackRecord"/> for the given database identifier, or <see langword="null"/> when not found.
    /// </summary>
    /// <param name="id">Database track identifier.</param>
    /// <returns>The matching <see cref="TrackRecord"/>, or <see langword="null"/>.</returns>
    public TrackRecord? GetTrackById(long id)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM tracks WHERE id = $id LIMIT 1;";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapRow(reader) : null;
    }

    /// <summary>
    /// Determines whether tracks below a library root need a one-time metadata refresh for ReplayGain tags.
    /// </summary>
    /// <param name="rootPath">Configured library root path.</param>
    /// <returns><see langword="true"/> when the root has not yet completed the ReplayGain metadata refresh.</returns>
    public bool NeedsReplayGainMetadataScan(string rootPath) =>
        !string.Equals(GetMeta(GetReplayGainScanKey(rootPath)), "done", StringComparison.Ordinal);

    /// <summary>
    /// Marks the one-time ReplayGain metadata refresh as complete for a library root.
    /// </summary>
    /// <param name="rootPath">Configured library root path.</param>
    public void MarkReplayGainMetadataScanned(string rootPath) =>
        SetMeta(GetReplayGainScanKey(rootPath), "done");

    /// <summary>
    /// Determines whether tracks below a library root need a one-time metadata refresh for
    /// compilation and album-artist attribution.
    /// </summary>
    /// <param name="rootPath">Configured library root path.</param>
    /// <returns><see langword="true"/> when the attribution refresh has not completed.</returns>
    public bool NeedsArtistAttributionScan(string rootPath) =>
        !string.Equals(GetMeta(GetArtistAttributionScanKey(rootPath)), "done", StringComparison.Ordinal);

    /// <summary>Marks the one-time artist-attribution metadata refresh as complete.</summary>
    /// <param name="rootPath">Configured library root path.</param>
    public void MarkArtistAttributionScanned(string rootPath) =>
        SetMeta(GetArtistAttributionScanKey(rootPath), "done");

    private static string GetReplayGainScanKey(string rootPath)
    {
        var normalizedPath = Path.GetFullPath(rootPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedPath)));
        return $"replay_gain_metadata_v1_{hash}";
    }

    private static string GetArtistAttributionScanKey(string rootPath)
    {
        var normalizedPath = Path.GetFullPath(rootPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedPath)));
        return $"artist_attribution_v1_{hash}";
    }

    public void UpdateDownloadedLyrics(
        string path,
        string? plainLyrics,
        string? syncedLyrics,
        string source)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE tracks
            SET downloaded_lyrics = $plain,
                synced_lyrics = $synced,
                lyrics_source = $source,
                lyrics_fetched_at = $fetched_at
            WHERE path = $path;
            """;
        Add(cmd, "$plain", (object?)plainLyrics ?? DBNull.Value);
        Add(cmd, "$synced", (object?)syncedLyrics ?? DBNull.Value);
        Add(cmd, "$source", source);
        Add(cmd, "$fetched_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Add(cmd, "$path", path);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Stores an album-level ReplayGain value for selected tracks.</summary>
    /// <param name="trackIds">Database track identifiers to update.</param>
    /// <param name="albumGain">Album-level ReplayGain value in dB text form.</param>
    /// <param name="onlyMissing">When true, existing album ReplayGain values are preserved.</param>
    /// <returns>The number of rows updated.</returns>
    public int UpdateReplayGainAlbumForTracks(
        IEnumerable<long> trackIds,
        string albumGain,
        bool onlyMissing = true)
    {
        var ids = trackIds.Distinct().ToList();
        if (ids.Count == 0 || string.IsNullOrWhiteSpace(albumGain))
            return 0;

        var updated = 0;
        foreach (var batch in ids.Chunk(500))
        {
            using var cmd = _conn.CreateCommand();
            var parameters = batch.Select((id, index) =>
            {
                var name = $"$id{index}";
                Add(cmd, name, id);
                return name;
            }).ToList();
            cmd.CommandText = $"""
                UPDATE tracks
                SET replay_gain_album = $album_gain
                WHERE id IN ({string.Join(", ", parameters)})
                  AND ($only_missing = 0 OR replay_gain_album IS NULL OR TRIM(replay_gain_album) = '');
                """;
            Add(cmd, "$album_gain", albumGain);
            Add(cmd, "$only_missing", onlyMissing ? 1 : 0);
            updated += cmd.ExecuteNonQuery();
        }

        return updated;
    }

    /// <summary>Stores a track-level ReplayGain value for one track.</summary>
    /// <param name="trackId">Database track identifier.</param>
    /// <param name="trackGain">Track-level ReplayGain value in dB text form.</param>
    /// <param name="onlyMissing">When true, an existing track ReplayGain value is preserved.</param>
    /// <returns><see langword="true"/> when a row was updated.</returns>
    public bool UpdateReplayGainTrack(
        long trackId,
        string trackGain,
        bool onlyMissing = true)
    {
        if (string.IsNullOrWhiteSpace(trackGain))
            return false;

        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE tracks
            SET replay_gain_track = $track_gain
            WHERE id = $id
              AND ($only_missing = 0 OR replay_gain_track IS NULL OR TRIM(replay_gain_track) = '');
            """;
        Add(cmd, "$track_gain", trackGain);
        Add(cmd, "$id", trackId);
        Add(cmd, "$only_missing", onlyMissing ? 1 : 0);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>Stores downloaded plain and synchronised lyrics for the track with the given identifier.</summary>
    /// <param name="trackId">Database identifier of the track to update.</param>
    /// <param name="plainLyrics">Unsynchronised plain-text lyrics, or <see langword="null"/>.</param>
    /// <param name="syncedLyrics">LRC-formatted synchronised lyrics, or <see langword="null"/>.</param>
    /// <param name="source">Label identifying where the lyrics were obtained.</param>
    /// <returns><see langword="true"/> when a matching track row was updated.</returns>
    public bool UpdateDownloadedLyricsById(
        long trackId,
        string? plainLyrics,
        string? syncedLyrics,
        string source)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE tracks
            SET downloaded_lyrics = $plain,
                synced_lyrics = $synced,
                lyrics_source = $source,
                lyrics_fetched_at = $fetched_at
            WHERE id = $id;
            """;
        Add(cmd, "$plain", (object?)plainLyrics ?? DBNull.Value);
        Add(cmd, "$synced", (object?)syncedLyrics ?? DBNull.Value);
        Add(cmd, "$source", source);
        Add(cmd, "$fetched_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Add(cmd, "$id", trackId);
        return cmd.ExecuteNonQuery() > 0;
    }

    public IEnumerable<TrackRecord> GetAll()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM tracks ORDER BY album_artist, album, disc_number, track_number;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            yield return MapRow(reader);
    }

    /// <summary>Loads tracks whose primary artist or album artist matches the specified artist.</summary>
    /// <param name="artistId">Artist identifier to match against track and album ownership.</param>
    /// <returns>Tracks affected by a rename or merge of the specified artist.</returns>
    public List<TrackRecord> GetTracksForArtistSearchIndex(long artistId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT t.*
            FROM tracks t
            LEFT JOIN albums al ON al.id = t.album_id
            WHERE t.artist_id = $artist_id
               OR al.artist_id = $artist_id
            ORDER BY t.album_artist, t.album, t.disc_number, t.track_number;
            """;
        Add(cmd, "$artist_id", artistId);
        using var reader = cmd.ExecuteReader();
        var result = new List<TrackRecord>();
        while (reader.Read())
            result.Add(MapRow(reader));
        return result;
    }

    /// <summary>Loads distinct album artists without track rows, artwork BLOBs, or biography text.</summary>
    /// <returns>Album artists ordered by display name.</returns>
    public List<ArtistInfo> GetArtistsLite()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT ar.id, ar.name, COALESCE((SELECT ps.is_favorite FROM profile_artist_state ps WHERE ps.profile_id = $profile AND ps.artist_id = ar.id), ar.is_favorite), NULL AS biography, ar.image_path,
                   profile_source_url, profile_language, profile_fetched_at,
                   image_is_manual
            FROM artists ar
            WHERE EXISTS (
                SELECT 1
                FROM albums al
                JOIN tracks t ON t.album_id = al.id
                WHERE al.artist_id = ar.id
            )
            ORDER BY CASE WHEN ar.name = '' THEN 1 ELSE 0 END,
                     ar.name COLLATE NOCASE;
            """;
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<ArtistInfo>();
        while (reader.Read())
            result.Add(new ArtistInfo(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt32(2) != 0,
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetInt64(7),
                reader.GetInt32(8) != 0));
        return result;
    }

    /// <summary>Loads compact album-artist rows including cached profile metadata but no track rows.</summary>
    /// <returns>Album artists ordered by display name.</returns>
    public List<ArtistInfo> GetArtistsWithProfiles()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT ar.id, ar.name, COALESCE((SELECT ps.is_favorite FROM profile_artist_state ps WHERE ps.profile_id = $profile AND ps.artist_id = ar.id), ar.is_favorite), ar.biography, ar.image_path,
                   ar.profile_source_url, ar.profile_language, ar.profile_fetched_at,
                   ar.image_is_manual
            FROM artists ar
            WHERE EXISTS (
                SELECT 1
                FROM albums al
                JOIN tracks t ON t.album_id = al.id
                WHERE al.artist_id = ar.id
            )
            ORDER BY CASE WHEN ar.name = '' THEN 1 ELSE 0 END,
                     ar.name COLLATE NOCASE;
            """;
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<ArtistInfo>();
        while (reader.Read())
            result.Add(new ArtistInfo(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt32(2) != 0,
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetInt64(7),
                reader.GetInt32(8) != 0));
        return result;
    }

    /// <summary>
    /// Reconciles album artists across every track of an album. Explicit, consistent album-artist
    /// tags win; albums with only inferred and differing track artists are assigned to
    /// <c>Various Artists</c>. Primary track artists remain unchanged.
    /// </summary>
    /// <returns>Paths whose inferred album-artist value changed.</returns>
    public IReadOnlyList<string> ReconcileAlbumArtists()
    {
        var albums = new Dictionary<long, List<AlbumArtistCandidate>>();
        using (var cmd = _conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT album_id, path, artist, album_artist, album_artist_inferred, compilation
                FROM tracks
                WHERE album_id IS NOT NULL
                ORDER BY album_id, disc_number, track_number, id;
                """;
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var albumId = reader.GetInt64(0);
                if (!albums.TryGetValue(albumId, out var candidates))
                {
                    candidates = [];
                    albums.Add(albumId, candidates);
                }

                candidates.Add(new AlbumArtistCandidate(
                    reader.GetString(1),
                    reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                    reader.GetInt32(4) != 0,
                    reader.GetInt32(5) != 0));
            }
        }

        var changedPaths = new List<string>();
        using var tx = _conn.BeginTransaction();
        foreach (var (albumId, candidates) in albums)
        {
            var explicitAlbumArtists = DistinctArtistNames(
                candidates.Where(candidate => !candidate.AlbumArtistInferred)
                    .Select(candidate => candidate.AlbumArtist));
            string targetName;
            if (explicitAlbumArtists.Count == 1)
            {
                targetName = explicitAlbumArtists[0];
            }
            else if (explicitAlbumArtists.Count > 1)
            {
                targetName = "Various Artists";
            }
            else
            {
                var trackArtists = DistinctArtistNames(candidates.Select(candidate => candidate.Artist));
                targetName = candidates.Any(candidate => candidate.Compilation)
                    ? "Various Artists"
                    : trackArtists.Count == 1
                    ? trackArtists[0]
                    : "Various Artists";
            }

            if (string.IsNullOrWhiteSpace(targetName))
                continue;

            var targetId = EnsureArtist(targetName, tx);
            using (var updateAlbum = _conn.CreateCommand())
            {
                updateAlbum.Transaction = tx;
                updateAlbum.CommandText = "UPDATE albums SET artist_id = $artist_id WHERE id = $album_id;";
                Add(updateAlbum, "$artist_id", targetId);
                Add(updateAlbum, "$album_id", albumId);
                updateAlbum.ExecuteNonQuery();
            }

            using var updateTracks = _conn.CreateCommand();
            updateTracks.Transaction = tx;
            updateTracks.CommandText = """
                UPDATE tracks
                SET album_artist = $album_artist,
                    sort_album_artist = NULL
                WHERE album_id = $album_id
                  AND album_artist_inferred = 1
                  AND album_artist <> $album_artist COLLATE NOCASE
                RETURNING path;
                """;
            Add(updateTracks, "$album_artist", targetName);
            Add(updateTracks, "$album_id", albumId);
            using var changedReader = updateTracks.ExecuteReader();
            while (changedReader.Read())
                changedPaths.Add(changedReader.GetString(0));
        }

        tx.Commit();
        return changedPaths;
    }

    private static List<string> DistinctArtistNames(IEnumerable<string?> names) =>
        names.Select(ArtistNameNormalizer.NormalizeDisplayName)
            .Where(name => name.Length > 0)
            .GroupBy(ArtistNameNormalizer.CreateComparisonKey, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();

    private sealed record AlbumArtistCandidate(
        string Path,
        string Artist,
        string AlbumArtist,
        bool AlbumArtistInferred,
        bool Compilation);

    public ArtistInfo? GetArtistById(long artistId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, name, is_favorite, biography, image_path,
                   profile_source_url, profile_language, profile_fetched_at,
                   image_is_manual, musicbrainz_artist_id
            FROM artists
            WHERE id = $id
            LIMIT 1;
            """;
        Add(cmd, "$id", artistId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapArtistInfo(reader) : null;
    }

    /// <summary>Loads artist rows for the specified artist identifiers.</summary>
    /// <param name="ids">Artist identifiers.</param>
    /// <returns>Matching artists ordered by display name.</returns>
    public List<ArtistInfo> GetArtistsByIds(IEnumerable<long> ids)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0)
            return [];

        using var cmd = _conn.CreateCommand();
        var parameters = idList.Select((id, i) => { var name = $"$id{i}"; Add(cmd, name, id); return name; }).ToList();
        cmd.CommandText = $"""
            SELECT id, name, is_favorite, biography, image_path,
                   profile_source_url, profile_language, profile_fetched_at,
                   image_is_manual, musicbrainz_artist_id
            FROM artists
            WHERE id IN ({string.Join(", ", parameters)})
            ORDER BY CASE WHEN name = '' THEN 1 ELSE 0 END,
                     name COLLATE NOCASE;
            """;
        using var reader = cmd.ExecuteReader();
        var result = new List<ArtistInfo>();
        while (reader.Read())
            result.Add(MapArtistInfo(reader));
        return result;
    }

    public ArtistInfo? GetArtistByTrackPath(string path)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT ar.id, ar.name, COALESCE((SELECT ps.is_favorite FROM profile_artist_state ps WHERE ps.profile_id = $profile AND ps.artist_id = ar.id), ar.is_favorite), ar.biography, ar.image_path,
                   ar.profile_source_url, ar.profile_language, ar.profile_fetched_at,
                   ar.image_is_manual, ar.musicbrainz_artist_id
            FROM tracks t
            JOIN artists ar ON ar.id = t.artist_id
            WHERE t.path = $path
            LIMIT 1;
            """;
        Add(cmd, "$path", path);
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapArtistInfo(reader) : null;
    }

    public void UpdateArtistProfile(
        long artistId,
        string? biography,
        string? imagePath,
        string? sourceUrl,
        string language)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE artists
            SET biography = $biography,
                image_path = CASE
                    WHEN image_is_manual = 1 THEN image_path
                    ELSE COALESCE($image_path, image_path)
                END,
                profile_source_url = $source_url,
                profile_language = $language,
                profile_fetched_at = $fetched_at
            WHERE id = $id;
            """;
        Add(cmd, "$biography", (object?)biography ?? DBNull.Value);
        Add(cmd, "$image_path", (object?)imagePath ?? DBNull.Value);
        Add(cmd, "$source_url", (object?)sourceUrl ?? DBNull.Value);
        Add(cmd, "$language", language);
        Add(cmd, "$fetched_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Add(cmd, "$id", artistId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Stores a manually selected image path for an artist.</summary>
    /// <param name="artistId">Artist identifier.</param>
    /// <param name="imagePath">Absolute path to the cached artist image.</param>
    /// <returns><see langword="true"/> when an artist row was updated.</returns>
    public bool UpdateArtistImage(long artistId, string imagePath)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE artists
            SET image_path = $image_path,
                image_is_manual = 1
            WHERE id = $id;
            """;
        Add(cmd, "$image_path", imagePath);
        Add(cmd, "$id", artistId);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>Clears the cached image and manual-image marker for an artist.</summary>
    /// <param name="artistId">Artist identifier.</param>
    /// <returns><see langword="true"/> when an artist row was updated.</returns>
    public bool ClearArtistImage(long artistId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE artists
            SET image_path = NULL,
                image_is_manual = 0
            WHERE id = $id;
            """;
        Add(cmd, "$id", artistId);
        return cmd.ExecuteNonQuery() > 0;
    }

    public ArtistInfo? FindArtistByName(string artistName, long? excludeArtistId = null)
    {
        var comparisonKey = ArtistNameNormalizer.CreateComparisonKey(artistName);
        if (comparisonKey.Length == 0)
            return null;

        return GetArtistsLite()
            .FirstOrDefault(artist =>
                artist.Id != excludeArtistId &&
                string.Equals(
                    ArtistNameNormalizer.CreateComparisonKey(artist.Artist),
                    comparisonKey,
                    StringComparison.Ordinal));
    }

    public ArtistRenameResult RenameArtist(long artistId, string artistName)
    {
        var normalizedName = ArtistNameNormalizer.NormalizeDisplayName(artistName);
        if (normalizedName.Length == 0)
            throw new ArgumentException("Artist name is required.", nameof(artistName));
        if (FindArtistByName(normalizedName, artistId) is not null)
            throw new InvalidOperationException("An artist with this name already exists.");

        using var tx = _conn.BeginTransaction();
        var previousName = GetArtistName(tx, artistId)
            ?? throw new InvalidOperationException("The artist no longer exists.");
        UpsertArtistAlias(tx, ArtistNameNormalizer.CreateComparisonKey(previousName), artistId);
        var renamedRows = ExecuteInTransaction(tx,
            "UPDATE artists SET name = $name WHERE id = $id;",
            ("$name", normalizedName), ("$id", artistId));
        if (renamedRows != 1)
            throw new InvalidOperationException("The artist could not be renamed.");
        UpdateDenormalizedArtistNames(tx, artistId, normalizedName);
        tx.Commit();
        ClearArtistIdentityCache();
        return new ArtistRenameResult(artistId, normalizedName, false);
    }

    public ArtistRenameResult MergeArtists(
        long currentArtistId,
        long matchingArtistId,
        long preferredArtistId,
        string artistName)
    {
        if (currentArtistId == matchingArtistId)
            throw new ArgumentException("Two different artists are required.");
        if (preferredArtistId != currentArtistId && preferredArtistId != matchingArtistId)
            throw new ArgumentException("The preferred artist must be one of the merged artists.");

        var normalizedName = ArtistNameNormalizer.NormalizeDisplayName(artistName);
        if (normalizedName.Length == 0)
            throw new ArgumentException("Artist name is required.", nameof(artistName));

        var survivorId = preferredArtistId;
        var duplicateId = preferredArtistId == currentArtistId ? matchingArtistId : currentArtistId;

        using var tx = _conn.BeginTransaction();
        var currentName = GetArtistName(tx, currentArtistId);
        var matchingName = GetArtistName(tx, matchingArtistId);
        ExecuteInTransaction(tx,
            "UPDATE artist_aliases SET artist_id = $survivor WHERE artist_id = $duplicate;",
            ("$survivor", survivorId), ("$duplicate", duplicateId));
        UpsertArtistAlias(tx, ArtistNameNormalizer.CreateComparisonKey(currentName), survivorId);
        UpsertArtistAlias(tx, ArtistNameNormalizer.CreateComparisonKey(matchingName), survivorId);
        MergeArtistAlbums(tx, survivorId, duplicateId);
        ExecuteInTransaction(tx,
            "UPDATE tracks SET artist_id = $survivor WHERE artist_id = $duplicate;",
            ("$survivor", survivorId), ("$duplicate", duplicateId));
        ExecuteInTransaction(tx, """
            UPDATE artists
            SET is_favorite = MAX(is_favorite, (SELECT is_favorite FROM artists WHERE id = $duplicate))
            WHERE id = $survivor;
            """,
            ("$survivor", survivorId), ("$duplicate", duplicateId));
        ExecuteInTransaction(tx,
            "DELETE FROM artists WHERE id = $duplicate;",
            ("$duplicate", duplicateId));
        ExecuteInTransaction(tx,
            "UPDATE artists SET name = $name WHERE id = $survivor;",
            ("$name", normalizedName), ("$survivor", survivorId));
        UpdateDenormalizedArtistNames(tx, survivorId, normalizedName);
        tx.Commit();
        ClearArtistIdentityCache();
        return new ArtistRenameResult(survivorId, normalizedName, true);
    }

    private string? GetArtistName(SqliteTransaction tx, long artistId)
    {
        using var command = _conn.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SELECT name FROM artists WHERE id = $id LIMIT 1;";
        Add(command, "$id", artistId);
        return command.ExecuteScalar() as string;
    }

    private void UpsertArtistAlias(SqliteTransaction tx, string aliasKey, long artistId)
    {
        if (aliasKey.Length == 0)
            return;

        ExecuteInTransaction(tx, """
            INSERT INTO artist_aliases (alias_key, artist_id)
            VALUES ($alias_key, $artist_id)
            ON CONFLICT(alias_key) DO UPDATE SET artist_id = excluded.artist_id;
            """,
            ("$alias_key", aliasKey), ("$artist_id", artistId));
    }

    private void MergeArtistAlbums(SqliteTransaction tx, long survivorId, long duplicateId)
    {
        var duplicateAlbums = new List<(long Id, string Title, string SourceDirectory)>();
        using (var command = _conn.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = """
                SELECT id, title, source_directory
                FROM albums
                WHERE artist_id = $artist_id;
                """;
            Add(command, "$artist_id", duplicateId);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                duplicateAlbums.Add((
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetString(2)));
            }
        }

        foreach (var duplicateAlbum in duplicateAlbums)
        {
            var survivorAlbumId = ExecuteScalarInTransaction(tx, """
                SELECT id
                FROM albums
                WHERE artist_id = $artist_id
                  AND title = $title COLLATE NOCASE
                  AND source_directory = $source_directory COLLATE NOCASE
                LIMIT 1;
                """,
                ("$artist_id", survivorId),
                ("$title", duplicateAlbum.Title),
                ("$source_directory", duplicateAlbum.SourceDirectory));

            if (survivorAlbumId is long existingAlbumId)
            {
                ExecuteInTransaction(tx,
                    "UPDATE tracks SET album_id = $survivor_album WHERE album_id = $duplicate_album;",
                    ("$survivor_album", existingAlbumId), ("$duplicate_album", duplicateAlbum.Id));
                ExecuteInTransaction(tx, """
                    UPDATE albums
                    SET is_favorite = MAX(is_favorite, (SELECT is_favorite FROM albums WHERE id = $duplicate_album)),
                        artwork_id = COALESCE(artwork_id, (SELECT artwork_id FROM albums WHERE id = $duplicate_album))
                    WHERE id = $survivor_album;
                    """,
                    ("$survivor_album", existingAlbumId), ("$duplicate_album", duplicateAlbum.Id));
                ExecuteInTransaction(tx,
                    "DELETE FROM albums WHERE id = $duplicate_album;",
                    ("$duplicate_album", duplicateAlbum.Id));
            }
            else
            {
                ExecuteInTransaction(tx,
                    "UPDATE albums SET artist_id = $survivor WHERE id = $album_id;",
                    ("$survivor", survivorId), ("$album_id", duplicateAlbum.Id));
            }
        }
    }

    private void UpdateDenormalizedArtistNames(
        SqliteTransaction tx,
        long artistId,
        string artistName)
    {
        ExecuteInTransaction(tx, """
            UPDATE tracks
            SET artist = $artist_name,
                sort_artist = NULL
            WHERE artist_id = $artist_id;

            UPDATE tracks
            SET album_artist = $artist_name,
                sort_album_artist = NULL
            WHERE album_id IN (
                SELECT id FROM albums WHERE artist_id = $artist_id
            );
            """,
            ("$artist_name", artistName), ("$artist_id", artistId));
    }

    /// <summary>Loads compact album rows identified by album title and album artist.</summary>
    /// <param name="includeArtwork">Whether cached artwork paths should be included.</param>
    /// <returns>Albums ordered by title and album artist.</returns>
    public List<AlbumInfo> GetAlbumsLite(bool includeArtwork = false) => ReadAlbumsLite(includeArtwork, null);

    /// <summary>Loads only existing compact albums with the requested stable identifiers.</summary>
    /// <param name="ids">Album identifiers; duplicates and missing identifiers are ignored.</param>
    /// <returns>Matching albums with artwork paths and active-profile favorites.</returns>
    public List<AlbumInfo> GetAlbumsByIds(IEnumerable<long> ids) => ReadAlbumsLite(true, ids.Distinct().ToList());

    /// <summary>Reads compact albums, optionally restricting the query to selected identifiers.</summary>
    /// <param name="includeArtwork">Whether artwork paths are included.</param>
    /// <param name="ids">Selected identifiers, or null for the complete catalog.</param>
    /// <returns>Matching compact albums.</returns>
    private List<AlbumInfo> ReadAlbumsLite(bool includeArtwork, IReadOnlyList<long>? ids)
    {
        if (ids is { Count: 0 }) return [];
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = includeArtwork ? """
            SELECT
                al.id,
                al.title,
                ar.name,
                CASE WHEN al.year = 0 THEN NULL ELSE al.year END AS year,
                aw.thumb_320_path,
                aw.thumb_96_path,
                COALESCE((SELECT ps.is_favorite FROM profile_album_state ps WHERE ps.profile_id = $profile AND ps.album_id = al.id), al.is_favorite),
                al.artist_id
            FROM albums al
            LEFT JOIN artists ar ON ar.id = al.artist_id
            LEFT JOIN artworks aw ON aw.id = al.artwork_id
            WHERE EXISTS (SELECT 1 FROM tracks t WHERE t.album_id = al.id)
            ORDER BY
                CASE WHEN al.title = '' THEN 1 ELSE 0 END,
                al.title COLLATE NOCASE,
                ar.name COLLATE NOCASE;
            """ : """
            SELECT
                al.id,
                al.title,
                ar.name,
                CASE WHEN al.year = 0 THEN NULL ELSE al.year END AS year,
                NULL AS thumb_320_path,
                NULL AS thumb_96_path,
                COALESCE((SELECT ps.is_favorite FROM profile_album_state ps WHERE ps.profile_id = $profile AND ps.album_id = al.id), al.is_favorite),
                al.artist_id
            FROM albums al
            LEFT JOIN artists ar ON ar.id = al.artist_id
            WHERE EXISTS (SELECT 1 FROM tracks t WHERE t.album_id = al.id)
            ORDER BY
                CASE WHEN al.title = '' THEN 1 ELSE 0 END,
                al.title COLLATE NOCASE,
                ar.name COLLATE NOCASE;
            """;
        if (ids is not null)
        {
            var parameters = ids.Select((id, index) =>
            {
                var name = $"$album{index}";
                Add(cmd, name, id);
                return name;
            });
            cmd.CommandText = cmd.CommandText.Replace("WHERE EXISTS", $"WHERE al.id IN ({string.Join(",", parameters)}) AND EXISTS", StringComparison.Ordinal);
        }
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<AlbumInfo>();
        while (reader.Read())
            result.Add(new AlbumInfo(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) || reader.GetInt32(3) == 0 ? null : reader.GetInt32(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetInt32(6) != 0,
                reader.IsDBNull(7) ? null : reader.GetInt64(7)));
        return result;
    }

    /// <summary>Loads one album by its stable database identifier.</summary>
    /// <param name="albumId">Album identifier.</param>
    /// <returns>The matching album, or <see langword="null"/> when it does not exist.</returns>
    public AlbumInfo? GetAlbumById(long albumId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                al.id,
                al.title,
                ar.name,
                CASE WHEN al.year = 0 THEN NULL ELSE al.year END,
                aw.thumb_320_path,
                aw.thumb_96_path,
                COALESCE((SELECT ps.is_favorite FROM profile_album_state ps WHERE ps.profile_id = $profile AND ps.album_id = al.id), al.is_favorite),
                al.artist_id
            FROM albums al
            LEFT JOIN artists ar ON ar.id = al.artist_id
            LEFT JOIN artworks aw ON aw.id = al.artwork_id
            WHERE al.id = $album_id
              AND EXISTS (SELECT 1 FROM tracks t WHERE t.album_id = al.id)
            LIMIT 1;
            """;
        Add(cmd, "$album_id", albumId);
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new AlbumInfo(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetInt32(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetInt32(6) != 0,
                reader.IsDBNull(7) ? null : reader.GetInt64(7))
            : null;
    }

    /// <summary>
    /// Rebuilds album assignments using album title and physical source directory
    /// as the identity while preserving matching favorites and artwork.
    /// </summary>
    public void RebuildAlbumsFromAlbumArtists()
        => RebuildAlbumsByPhysicalDirectory();

    private void RebuildAlbumsByPhysicalDirectory()
    {
        using var tx = _conn.BeginTransaction();
        using var select = _conn.CreateCommand();
        select.Transaction = tx;
        select.CommandText = """
            SELECT
                t.id,
                COALESCE(TRIM(t.album), ''),
                NULLIF(TRIM(t.album_artist), ''),
                NULLIF(TRIM(t.artist), ''),
                t.year,
                COALESCE(t.source_path, t.path),
                al.id,
                al.artwork_id,
                COALESCE(al.is_favorite, 0)
            FROM tracks t
            LEFT JOIN albums al ON al.id = t.album_id;
            """;
        using var reader = select.ExecuteReader();
        var rows = new List<(
            long Id,
            string Album,
            string? AlbumArtist,
            string? Artist,
            int? Year,
            string SourcePath,
            long? OldAlbumId,
            long? ArtworkId,
            bool IsFavorite)>();
        while (reader.Read())
            rows.Add((
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetInt64(6),
                reader.IsDBNull(7) ? null : reader.GetInt64(7),
                reader.GetInt32(8) != 0));
        reader.Close();

        ExecuteInTransaction(tx, "UPDATE tracks SET album_id = NULL;");
        ExecuteInTransaction(tx, "DROP TABLE albums;");
        CreateAlbumsTable(tx);
        ExecuteInTransaction(tx, """
            CREATE TEMP TABLE album_rebuild_map (
                album_title   TEXT NOT NULL,
                album_path    TEXT NOT NULL,
                album_id      INTEGER NOT NULL,
                PRIMARY KEY (album_title, album_path)
            );
            """);

        var albumGroups = rows
            .GroupBy(row => MakeAlbumDirectoryKey(
                row.Album,
                GetPhysicalAlbumDirectory(row.SourcePath)),
                StringComparer.OrdinalIgnoreCase);
        var splitOldAlbumIds = rows
            .Where(row => row.OldAlbumId.HasValue)
            .GroupBy(row => row.OldAlbumId!.Value)
            .Where(group => group
                .Select(row => MakeAlbumDirectoryKey(
                    row.Album,
                    GetPhysicalAlbumDirectory(row.SourcePath)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Skip(1)
                .Any())
            .Select(group => group.Key)
            .ToHashSet();
        foreach (var group in albumGroups)
        {
            var row = group.First();
            var albumDirectory = GetPhysicalAlbumDirectory(row.SourcePath);
            var albumArtists = group
                .Select(item => ArtistNameNormalizer.NormalizeDisplayName(item.AlbumArtist))
                .Where(value => value.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var primaryArtists = group
                .Select(item => ArtistNameNormalizer.NormalizeDisplayName(item.Artist))
                .Where(value => value.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var displayArtist = albumArtists.Count == 1
                ? albumArtists[0]
                : albumArtists.Count == 0 && primaryArtists.Count == 1
                    ? primaryArtists[0]
                    : null;
            var oldAlbumWasSplit = group.Any(item =>
                item.OldAlbumId is long oldAlbumId &&
                splitOldAlbumIds.Contains(oldAlbumId));
            var artworkId = group.Select(item => item.ArtworkId)
                .FirstOrDefault(id => id.HasValue);
            if (oldAlbumWasSplit)
            {
                var artwork = TryReadEmbeddedArtwork(row.SourcePath);
                artworkId = artwork.Data is null
                    ? artworkId
                    : EnsureArtwork(artwork.Data, artwork.MimeType, tx);
            }
            var albumId = EnsureAlbum(
                row.Album,
                displayArtist,
                group.Select(item => item.Year).FirstOrDefault(year => year.HasValue),
                artworkId,
                albumDirectory,
                tx)!.Value;
            if (group.Any(item => item.IsFavorite))
            {
                ExecuteInTransaction(
                    tx,
                    "UPDATE albums SET is_favorite = 1 WHERE id = $album_id;",
                    ("$album_id", albumId));
            }

            ExecuteInTransaction(tx, """
                INSERT INTO album_rebuild_map (album_title, album_path, album_id)
                VALUES ($album_title, $album_path, $album_id);
                """,
                ("$album_title", row.Album),
                ("$album_path", albumDirectory),
                ("$album_id", albumId));
        }

        foreach (var group in albumGroups)
        {
            var albumTitle = group.First().Album;
            var albumPath = GetPhysicalAlbumDirectory(group.First().SourcePath);
            var albumId = ExecuteScalarInTransaction(tx, """
                SELECT album_id
                FROM album_rebuild_map
                WHERE album_title = $album_title
                  AND album_path = $album_path
                LIMIT 1;
                """,
                ("$album_title", albumTitle),
                ("$album_path", albumPath));
            foreach (var batch in group.Select(item => item.Id).Chunk(400))
            {
                using var update = _conn.CreateCommand();
                update.Transaction = tx;
                var parameters = batch.Select((id, index) =>
                {
                    var name = $"$id{index}";
                    Add(update, name, id);
                    return name;
                }).ToList();
                update.CommandText =
                    $"UPDATE tracks SET album_id = $album_id WHERE id IN ({string.Join(", ", parameters)});";
                Add(update, "$album_id", albumId);
                update.ExecuteNonQuery();
            }
        }
        ExecuteInTransaction(tx, "DROP TABLE album_rebuild_map;");
        tx.Commit();
    }

    private static (byte[]? Data, string? MimeType) TryReadEmbeddedArtwork(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return (null, null);

        try
        {
            using var tagFile = TagLib.File.Create(path);
            var picture = tagFile.Tag.Pictures?.FirstOrDefault(
                              candidate => candidate.Type == TagLib.PictureType.FrontCover)
                          ?? tagFile.Tag.Pictures?.FirstOrDefault();
            var data = picture?.Data?.Data;
            return data is { Length: > 0 }
                ? (data, string.IsNullOrWhiteSpace(picture?.MimeType)
                    ? null
                    : picture.MimeType.Trim())
                : (null, null);
        }
        catch
        {
            return (null, null);
        }
    }

    /// <summary>Finds one physical sample track path for every album without assigned artwork.</summary>
    /// <returns>Album identifiers with a readable sample path candidate.</returns>
    public List<(long AlbumId, string Path)> GetAlbumsMissingArtworkSamplePaths()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT al.id, MIN(COALESCE(NULLIF(t.source_path, ''), t.path)) AS sample_path
            FROM albums al
            JOIN tracks t ON t.album_id = al.id
            WHERE al.artwork_id IS NULL
            GROUP BY al.id;
            """;
        using var reader = cmd.ExecuteReader();
        var result = new List<(long AlbumId, string Path)>();
        while (reader.Read())
            result.Add((reader.GetInt64(0), reader.GetString(1)));
        return result;
    }

    /// <summary>Finds one physical sample track path for an album when it has no assigned artwork.</summary>
    /// <param name="albumId">Identifier of the album to inspect.</param>
    /// <returns>A readable sample path candidate, or <see langword="null"/> when the album has artwork or no tracks.</returns>
    public string? GetAlbumMissingArtworkSamplePath(long albumId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT MIN(COALESCE(NULLIF(t.source_path, ''), t.path)) AS sample_path
            FROM albums al
            JOIN tracks t ON t.album_id = al.id
            WHERE al.id = $album_id
              AND al.artwork_id IS NULL
            GROUP BY al.id;
            """;
        Add(cmd, "$album_id", albumId);
        return cmd.ExecuteScalar() as string;
    }

    public List<(long AlbumId, string ReleaseId)> GetAlbumsMissingArtworkReleaseIds()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT al.id, MIN(t.musicbrainz_release_id) AS release_id
            FROM albums al
            JOIN tracks t ON t.album_id = al.id
            WHERE al.artwork_id IS NULL
              AND t.musicbrainz_release_id IS NOT NULL
              AND TRIM(t.musicbrainz_release_id) <> ''
            GROUP BY al.id;
            """;
        using var reader = cmd.ExecuteReader();
        var result = new List<(long AlbumId, string ReleaseId)>();
        while (reader.Read())
            result.Add((reader.GetInt64(0), reader.GetString(1)));
        return result;
    }

    /// <summary>Stores artwork bytes in the artwork cache and attaches the resulting artwork to an album.</summary>
    /// <param name="albumId">Album identifier.</param>
    /// <param name="data">Raw image bytes.</param>
    /// <param name="mimeType">Optional image MIME type.</param>
    /// <returns><see langword="true"/> when an album row was updated.</returns>
    public bool AttachArtworkToAlbum(long albumId, byte[] data, string? mimeType)
    {
        using var tx = _conn.BeginTransaction();
        var artworkId = EnsureArtwork(data, mimeType, tx);
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE albums
            SET artwork_id = $artwork_id
            WHERE id = $album_id;
            """;
        Add(cmd, "$artwork_id", artworkId);
        Add(cmd, "$album_id", albumId);
        var changed = cmd.ExecuteNonQuery() > 0;
        tx.Commit();
        return changed;
    }

    /// <summary>Detaches the currently assigned artwork from an album.</summary>
    /// <param name="albumId">Album identifier.</param>
    public void ClearArtworkFromAlbum(long albumId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "UPDATE albums SET artwork_id = NULL WHERE id = $album_id;";
        Add(cmd, "$album_id", albumId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Loads albums associated with an album artist or primary track artist.</summary>
    /// <param name="artistId">Artist identifier.</param>
    /// <param name="includeArtwork">Whether cached artwork paths should be included.</param>
    /// <returns>Matching albums ordered by title.</returns>
    public List<AlbumInfo> GetAlbumsByArtist(long artistId, bool includeArtwork = false)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = includeArtwork ? """
            SELECT
                al.id,
                al.title,
                ar.name,
                CASE WHEN al.year = 0 THEN NULL ELSE al.year END AS year,
                aw.thumb_320_path,
                aw.thumb_96_path,
                al.is_favorite
            FROM albums al
            LEFT JOIN artists ar ON ar.id = al.artist_id
            LEFT JOIN artworks aw ON aw.id = al.artwork_id
            WHERE EXISTS (SELECT 1 FROM tracks t WHERE t.album_id = al.id)
              AND (al.artist_id = $artist_id
               OR al.id IN (
                    SELECT DISTINCT album_id
                    FROM tracks
                    WHERE artist_id = $artist_id
                      AND album_id IS NOT NULL
               ))
            ORDER BY
                CASE WHEN al.title = '' THEN 1 ELSE 0 END,
                al.title COLLATE NOCASE;
            """ : """
            SELECT
                al.id,
                al.title,
                ar.name,
                CASE WHEN al.year = 0 THEN NULL ELSE al.year END AS year,
                NULL AS thumb_320_path,
                NULL AS thumb_96_path,
                al.is_favorite
            FROM albums al
            LEFT JOIN artists ar ON ar.id = al.artist_id
            WHERE EXISTS (SELECT 1 FROM tracks t WHERE t.album_id = al.id)
              AND (al.artist_id = $artist_id
               OR al.id IN (
                    SELECT DISTINCT album_id
                    FROM tracks
                    WHERE artist_id = $artist_id
                      AND album_id IS NOT NULL
               ))
            ORDER BY
                CASE WHEN al.title = '' THEN 1 ELSE 0 END,
                al.title COLLATE NOCASE;
            """;
        Add(cmd, "$artist_id", artistId);
        using var reader = cmd.ExecuteReader();
        var result = new List<AlbumInfo>();
        while (reader.Read())
            result.Add(new AlbumInfo(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetInt32(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetInt32(6) != 0,
                artistId));
        return result;
    }

    public long? GetTrackIdByPath(string path)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT id FROM tracks WHERE path = $path LIMIT 1;";
        cmd.Parameters.AddWithValue("$path", path);
        var value = cmd.ExecuteScalar();
        return value is null || value is DBNull ? null : Convert.ToInt64(value);
    }

    /// <summary>Records the start of a playback-history entry.</summary>
    /// <param name="path">Played local path, stream URL, or source identifier.</param>
    /// <param name="trackId">Local track identifier, or <see langword="null"/> for remote and non-library playback.</param>
    /// <param name="durationSeconds">Known total duration in seconds, or <see langword="null"/>.</param>
    /// <param name="mediaType">Media type stored with the history entry.</param>
    /// <param name="title">Display title captured at playback start.</param>
    /// <param name="subtitle">Display subtitle or artist captured at playback start.</param>
    /// <param name="album">Album or collection title captured at playback start.</param>
    /// <param name="externalId">Optional source-specific identifier for remote history actions.</param>
    /// <param name="genre">Genre captured at playback start for non-local tracks.</param>
    /// <returns>The new playback-history row identifier.</returns>
    public long RecordPlaybackStart(
        string path,
        long? trackId,
        double? durationSeconds,
        string mediaType = "track",
        string? title = null,
        string? subtitle = null,
        string? album = null,
        string? externalId = null,
        string? genre = null)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO play_history (
                profile_id, track_id, path, started_at, duration_seconds,
                media_type, title, subtitle, album, external_id, genre)
            VALUES (
                $profile_id, $track_id, $path, $started_at, $duration_seconds,
                $media_type, $title, $subtitle, $album, $external_id, $genre)
            RETURNING id;
            """;
        Add(cmd, "$track_id", trackId);
        Add(cmd, "$profile_id", ActiveProfileId);
        Add(cmd, "$path", path);
        Add(cmd, "$started_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Add(cmd, "$duration_seconds", durationSeconds);
        Add(cmd, "$media_type", mediaType);
        Add(cmd, "$title", title);
        Add(cmd, "$subtitle", subtitle);
        Add(cmd, "$album", string.IsNullOrWhiteSpace(album) ? null : album);
        Add(cmd, "$external_id", externalId);
        Add(cmd, "$genre", string.IsNullOrWhiteSpace(genre) ? null : genre);
        return (long)cmd.ExecuteScalar()!;
    }

    public void RecordPlaybackEnd(long historyId, double positionSeconds, bool completed)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE play_history
            SET ended_at = $ended_at,
                position_seconds = $position_seconds,
                completed = $completed
            WHERE id = $id;
            """;
        Add(cmd, "$ended_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Add(cmd, "$position_seconds", positionSeconds);
        Add(cmd, "$completed", completed ? 1 : 0);
        Add(cmd, "$id", historyId);
        cmd.ExecuteNonQuery();
    }

    public void Optimize()
    {
        Execute("PRAGMA wal_checkpoint(TRUNCATE);");
        Execute("VACUUM;");
        Execute("ANALYZE;");
    }

    public ArtistNormalizationResult NormalizeArtists()
    {
        using var tx = _conn.BeginTransaction();
        var artists = new List<(long Id, string Name, int Usage, bool Favorite)>();
        using (var cmd = _conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                SELECT ar.id, ar.name,
                       (SELECT COUNT(*) FROM tracks t WHERE t.artist_id = ar.id) +
                       (SELECT COUNT(*) FROM albums al WHERE al.artist_id = ar.id) AS usage_count,
                       ar.is_favorite
                FROM artists ar;
                """;
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                artists.Add((reader.GetInt64(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3) != 0));
        }

        var mergedArtists = 0;
        foreach (var group in artists.GroupBy(artist => ArtistNameNormalizer.CreateComparisonKey(artist.Name)))
        {
            var survivor = group
                .OrderByDescending(artist => artist.Usage)
                .ThenByDescending(artist => ArtistNameNormalizer.NormalizeDisplayName(artist.Name).Length)
                .ThenBy(artist => artist.Id)
                .First();
            var canonicalName = ArtistNameNormalizer.NormalizeDisplayName(survivor.Name);
            if (canonicalName.Length == 0 && group.Key.Length != 0)
                canonicalName = survivor.Name.Trim();

            foreach (var duplicate in group.Where(artist => artist.Id != survivor.Id))
            {
                ExecuteInTransaction(tx,
                    "UPDATE artist_aliases SET artist_id = $survivor WHERE artist_id = $duplicate;",
                    ("$survivor", survivor.Id), ("$duplicate", duplicate.Id));
                UpsertArtistAlias(
                    tx,
                    ArtistNameNormalizer.CreateComparisonKey(duplicate.Name),
                    survivor.Id);
                MergeArtistAlbums(tx, survivor.Id, duplicate.Id);
                ExecuteInTransaction(tx,
                    "UPDATE tracks SET artist_id = $survivor WHERE artist_id = $duplicate;",
                    ("$survivor", survivor.Id), ("$duplicate", duplicate.Id));
                ExecuteInTransaction(tx, """
                    UPDATE artists
                    SET is_favorite = MAX(is_favorite, (SELECT is_favorite FROM artists WHERE id = $duplicate)),
                        biography = COALESCE(biography, (SELECT biography FROM artists WHERE id = $duplicate)),
                        image_path = CASE
                            WHEN image_is_manual = 1 THEN image_path
                            WHEN (SELECT image_is_manual FROM artists WHERE id = $duplicate) = 1
                                THEN (SELECT image_path FROM artists WHERE id = $duplicate)
                            ELSE COALESCE(image_path, (SELECT image_path FROM artists WHERE id = $duplicate))
                        END,
                        image_is_manual = MAX(image_is_manual, (SELECT image_is_manual FROM artists WHERE id = $duplicate)),
                        profile_source_url = COALESCE(profile_source_url, (SELECT profile_source_url FROM artists WHERE id = $duplicate)),
                        profile_language = COALESCE(profile_language, (SELECT profile_language FROM artists WHERE id = $duplicate)),
                        profile_fetched_at = MAX(profile_fetched_at, (SELECT profile_fetched_at FROM artists WHERE id = $duplicate))
                    WHERE id = $survivor;
                    """,
                    ("$survivor", survivor.Id), ("$duplicate", duplicate.Id));
                ExecuteInTransaction(tx, "DELETE FROM artists WHERE id = $duplicate;", ("$duplicate", duplicate.Id));
                mergedArtists++;
            }

            ExecuteInTransaction(tx,
                "UPDATE artists SET name = $name WHERE id = $id;",
                ("$name", canonicalName), ("$id", survivor.Id));
            UpsertArtistAlias(tx, group.Key, survivor.Id);
        }

        ExecuteInTransaction(tx, """
            UPDATE tracks
            SET artist = COALESCE((SELECT name FROM artists WHERE id = tracks.artist_id), artist),
                sort_artist = NULL;

            UPDATE tracks
            SET album_artist = COALESCE((
                SELECT ar.name
                FROM albums al
                JOIN artists ar ON ar.id = al.artist_id
                WHERE al.id = tracks.album_id
            ), album_artist),
                sort_album_artist = NULL;
            """);

        var updatedTracks = Convert.ToInt32(ExecuteScalarInTransaction(
            tx,
            "SELECT COUNT(*) FROM tracks WHERE artist_id IS NOT NULL;"));
        tx.Commit();
        ClearArtistIdentityCache();
        return new ArtistNormalizationResult(mergedArtists, updatedTracks);
    }

    /// <summary>Loads compact track rows with active-profile favorites and personal ratings.</summary>
    /// <returns>All compact tracks ordered by display title without large payloads.</returns>
    public List<TrackListInfo> GetTrackList()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT
                path, file_name, title, artist, album, album_artist, genre, format, bitrate,
                duration, sort_title, id, COALESCE((SELECT ps.is_favorite FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), is_favorite), year, track_number, track_total,
                disc_number, disc_total, sample_rate, bit_depth, channels, composer, bpm,
                file_size, added_at, replay_gain_track, replay_gain_album, artist_id, album_id,
                COALESCE((SELECT ps.user_rating FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), user_rating), musicbrainz_rating, musicbrainz_rating_votes, musicbrainz_track_id,
                musicbrainz_rating_fetched_at, musicbrainz_genres, musicbrainz_tags,
                (SELECT af.camelot_key FROM track_audio_features af
                 WHERE af.track_id = tracks.id AND af.version = {AudioFeatureAnalysisService.CurrentVersion})
            FROM tracks
            ORDER BY COALESCE(sort_title, title, file_name) COLLATE NOCASE;
            """;
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<TrackListInfo>();
        while (reader.Read())
            result.Add(MapTrackListInfo(reader));
        return result;
    }

    /// <summary>Loads compact album tracks with active-profile favorites and personal ratings.</summary>
    /// <param name="albumId">Album identifier.</param>
    /// <param name="artistId">Optional primary-artist filter.</param>
    /// <returns>Matching tracks ordered by disc, track number and file name.</returns>
    public List<TrackListInfo> GetTrackListByAlbum(long albumId, long? artistId = null)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT
                path, file_name, title, artist, album, album_artist, genre, format, bitrate,
                duration, sort_title, id, COALESCE((SELECT ps.is_favorite FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), is_favorite), year, track_number, track_total,
                disc_number, disc_total, sample_rate, bit_depth, channels, composer, bpm,
                file_size, added_at, replay_gain_track, replay_gain_album, artist_id, album_id,
                COALESCE((SELECT ps.user_rating FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), user_rating), musicbrainz_rating, musicbrainz_rating_votes, musicbrainz_track_id,
                musicbrainz_rating_fetched_at, musicbrainz_genres, musicbrainz_tags,
                (SELECT af.camelot_key FROM track_audio_features af
                 WHERE af.track_id = tracks.id AND af.version = {AudioFeatureAnalysisService.CurrentVersion})
            FROM tracks
            WHERE album_id = $album_id
              AND ($artist_id IS NULL OR artist_id = $artist_id)
            ORDER BY
                COALESCE(disc_number, 0),
                COALESCE(track_number, 0),
                file_name COLLATE NOCASE;
            """;
        Add(cmd, "$album_id", albumId);
        Add(cmd, "$artist_id", artistId);
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<TrackListInfo>();
        while (reader.Read())
            result.Add(MapTrackListInfo(reader));
        return result;
    }

    /// <summary>
    /// Resolves the physical source directory for every track in an album selection.
    /// CUE tracks use their shared source file instead of the virtual <c>cue://</c> path.
    /// </summary>
    /// <param name="albumId">Database album identifier.</param>
    /// <param name="artistId">Optional primary-artist filter.</param>
    /// <returns>A mapping from track identifier to physical source directory.</returns>
    public Dictionary<long, string> GetAlbumTrackDirectories(long albumId, long? artistId = null)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, path, source_path
            FROM tracks
            WHERE album_id = $album_id
              AND ($artist_id IS NULL OR artist_id = $artist_id);
            """;
        Add(cmd, "$album_id", albumId);
        Add(cmd, "$artist_id", artistId);
        using var reader = cmd.ExecuteReader();
        var result = new Dictionary<long, string>();
        while (reader.Read())
        {
            var trackId = reader.GetInt64(0);
            var path = reader.IsDBNull(2) ? reader.GetString(1) : reader.GetString(2);
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
                result[trackId] = directory;
        }
        return result;
    }

    /// <summary>Loads requested compact tracks with active-profile favorites and ratings.</summary>
    /// <param name="ids">Track identifiers; duplicates are ignored.</param>
    /// <returns>Existing tracks in requested order with current personal state.</returns>
    public List<TrackListInfo> GetTrackListByIds(IEnumerable<long> ids)
    {
        const int batchSize = 500;
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0)
            return [];

        var result = new List<TrackListInfo>(idList.Count);
        foreach (var batch in idList.Chunk(batchSize))
        {
            using var cmd = _conn.CreateCommand();
            var parameters = batch.Select((id, i) =>
            {
                var name = $"$id{i}";
                Add(cmd, name, id);
                return name;
            }).ToList();
            cmd.CommandText = $"""
                SELECT
                    path, file_name, title, artist, album, album_artist, genre, format, bitrate,
                    duration, sort_title, id, COALESCE((SELECT ps.is_favorite FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), is_favorite), year, track_number, track_total,
                    disc_number, disc_total, sample_rate, bit_depth, channels, composer, bpm,
                    file_size, added_at, replay_gain_track, replay_gain_album, artist_id, album_id,
                    COALESCE((SELECT ps.user_rating FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), user_rating), musicbrainz_rating, musicbrainz_rating_votes, musicbrainz_track_id,
                    musicbrainz_rating_fetched_at, musicbrainz_genres, musicbrainz_tags,
                    (SELECT af.camelot_key FROM track_audio_features af
                     WHERE af.track_id = tracks.id AND af.version = {AudioFeatureAnalysisService.CurrentVersion})
                FROM tracks
                WHERE id IN ({string.Join(", ", parameters)});
                """;
            Add(cmd, "$profile", ActiveProfileId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                result.Add(MapTrackListInfo(reader));
        }

        var order = idList.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        return result.OrderBy(t => order[t.Id]).ToList();
    }

    /// <summary>Loads compact track metadata and active-profile personal state for the specified local file paths.</summary>
    /// <param name="paths">Absolute paths to resolve; duplicates are queried once.</param>
    /// <returns>Matching tracks in unspecified order.</returns>
    public List<TrackListInfo> GetTrackListByPaths(IEnumerable<string> paths)
    {
        const int batchSize = 400;
        var pathList = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (pathList.Count == 0)
            return [];

        var result = new List<TrackListInfo>(pathList.Count);
        foreach (var batch in pathList.Chunk(batchSize))
        {
            using var cmd = _conn.CreateCommand();
            var parameters = batch.Select((path, index) =>
            {
                var name = $"$path{index}";
                Add(cmd, name, path);
                return name;
            }).ToList();
            cmd.CommandText = $"""
                SELECT
                    path, file_name, title, artist, album, album_artist, genre, format, bitrate,
                    duration, sort_title, id, COALESCE((SELECT ps.is_favorite FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), is_favorite), year, track_number, track_total,
                    disc_number, disc_total, sample_rate, bit_depth, channels, composer, bpm,
                    file_size, added_at, replay_gain_track, replay_gain_album, artist_id, album_id,
                    COALESCE((SELECT ps.user_rating FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), user_rating), musicbrainz_rating, musicbrainz_rating_votes, musicbrainz_track_id,
                    musicbrainz_rating_fetched_at, musicbrainz_genres, musicbrainz_tags,
                    (SELECT af.camelot_key FROM track_audio_features af
                     WHERE af.track_id = tracks.id AND af.version = {AudioFeatureAnalysisService.CurrentVersion})
                FROM tracks
                WHERE path IN ({string.Join(", ", parameters)});
                """;
            Add(cmd, "$profile", ActiveProfileId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                result.Add(MapTrackListInfo(reader));
        }

        return result;
    }

    /// <summary>Loads the lightweight classification fields used by the interactive track filters.</summary>
    /// <returns>All local tracks with favourite, genre, format, and bitrate values.</returns>
    public List<TrackFacetInfo> GetTrackFacets()
    {
        var result = new List<TrackFacetInfo>();
        ReadTrackFacets(result);
        return result;
    }

    /// <summary>Loads lightweight classification fields for the requested tracks.</summary>
    /// <param name="ids">Track identifiers; duplicates are ignored.</param>
    /// <returns>Matching local facets with active-profile state, in unspecified order.</returns>
    public List<TrackFacetInfo> GetTrackFacetsByIds(IEnumerable<long> ids)
    {
        const int batchSize = 500;
        var result = new List<TrackFacetInfo>();
        foreach (var batch in ids.Distinct().Chunk(batchSize))
            ReadTrackFacets(result, batch);
        return result;
    }

    private void ReadTrackFacets(List<TrackFacetInfo> result, long[]? ids = null)
    {
        using var cmd = _conn.CreateCommand();
        const string query = """
            SELECT tracks.id,
                   COALESCE(ps.is_favorite, tracks.is_favorite),
                   genre, format, bitrate, album_id,
                   COALESCE(ps.user_rating, tracks.user_rating),
                   musicbrainz_rating, musicbrainz_rating_votes, musicbrainz_genres, musicbrainz_tags,
                   af.camelot_key
            FROM tracks
            LEFT JOIN profile_track_state ps ON ps.track_id = tracks.id AND ps.profile_id = $profile
            LEFT JOIN track_audio_features af ON af.track_id = tracks.id AND af.version = $audioFeatureVersion
            """;
        cmd.CommandText = query;
        if (ids is not null)
        {
            var parameters = ids.Select((id, index) =>
            {
                var name = $"$id{index}";
                Add(cmd, name, id);
                return name;
            });
            cmd.CommandText += $" WHERE tracks.id IN ({string.Join(", ", parameters)})";
        }
        Add(cmd, "$profile", ActiveProfileId);
        Add(cmd, "$audioFeatureVersion", AudioFeatureAnalysisService.CurrentVersion);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(new TrackFacetInfo(
                reader.GetInt64(0),
                reader.GetInt32(1) != 0,
                MusicBrainzGenreMetadata.Combine(
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    reader.IsDBNull(9) ? null : reader.GetString(9),
                    reader.IsDBNull(10) ? null : reader.GetString(10)),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                AlbumId: reader.IsDBNull(5) ? null : reader.GetInt64(5),
                UserRating: reader.GetInt32(6),
                MusicBrainzRating: reader.IsDBNull(7) ? null : reader.GetDouble(7),
                MusicBrainzRatingVotes: reader.IsDBNull(8) ? null : reader.GetInt32(8),
                CamelotKey: reader.IsDBNull(11) ? null : reader.GetString(11)));
    }

    /// <summary>
    /// Loads compact metadata and aggregated playback history used to resolve smart playlists.
    /// </summary>
    /// <returns>All local tracks with their smart-playlist and playback-history values.</returns>
    public List<SmartPlaylistTrackInfo> GetSmartPlaylistTracks()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                t.id,
                COALESCE((SELECT ps.is_favorite FROM profile_track_state ps
                          WHERE ps.profile_id = $profile AND ps.track_id = t.id), t.is_favorite),
                t.genre,
                t.format,
                t.bitrate,
                t.year,
                t.artist,
                t.album,
                t.duration,
                t.added_at,
                COALESCE(ph.play_count, 0) AS play_count,
                ph.last_played_at,
                COALESCE(t.sort_title, t.title, t.file_name) AS display_sort_title,
                t.album_id
            FROM tracks t
            LEFT JOIN (
                SELECT
                    track_id,
                    COUNT(*) AS play_count,
                    MAX(started_at) AS last_played_at
                FROM play_history
                WHERE profile_id = $profile AND media_type = 'track'
                  AND track_id IS NOT NULL
                GROUP BY track_id
            ) ph ON ph.track_id = t.id;
            """;
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<SmartPlaylistTrackInfo>();
        while (reader.Read())
            result.Add(new SmartPlaylistTrackInfo(
                reader.GetInt64(0),
                reader.GetInt32(1) != 0,
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetInt32(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : reader.GetDouble(8),
                reader.GetInt64(9),
                reader.GetInt32(10),
                reader.IsDBNull(11) ? null : reader.GetInt64(11),
                reader.GetString(12),
                AlbumId: reader.IsDBNull(13) ? null : reader.GetInt64(13)));
        return result;
    }

    public List<TrackListInfo> GetTrackListFiltered(IEnumerable<long> ids)
        => GetTrackListByIds(ids)
            .OrderBy(
                track => track.SortTitle ?? track.Title ?? track.FileName,
                StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static TrackListInfo MapTrackListInfo(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.IsDBNull(2) ? null : reader.GetString(2),
        reader.IsDBNull(3) ? null : reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetString(4),
        reader.IsDBNull(5) ? null : reader.GetString(5),
        reader.IsDBNull(6) ? null : reader.GetString(6),
        reader.IsDBNull(7) ? null : reader.GetString(7),
        reader.IsDBNull(8) ? null : reader.GetInt32(8),
        reader.IsDBNull(9) ? null : reader.GetDouble(9),
        reader.IsDBNull(10) ? null : reader.GetString(10),
        reader.GetInt64(11),
        reader.GetInt32(12) != 0,
        reader.IsDBNull(13) ? null : reader.GetInt32(13),
        reader.IsDBNull(14) ? null : reader.GetInt32(14),
        reader.IsDBNull(15) ? null : reader.GetInt32(15),
        reader.IsDBNull(16) ? null : reader.GetInt32(16),
        reader.IsDBNull(17) ? null : reader.GetInt32(17),
        reader.IsDBNull(18) ? null : reader.GetInt32(18),
        reader.IsDBNull(19) ? null : reader.GetInt32(19),
        reader.IsDBNull(20) ? null : reader.GetInt32(20),
        reader.IsDBNull(21) ? null : reader.GetString(21),
        reader.IsDBNull(22) ? null : reader.GetInt32(22),
        reader.IsDBNull(23) ? null : reader.GetInt64(23),
        reader.GetInt64(24),
        reader.IsDBNull(25) ? null : reader.GetString(25),
        reader.IsDBNull(26) ? null : reader.GetString(26),
        reader.IsDBNull(27) ? null : reader.GetInt64(27),
        reader.IsDBNull(28) ? null : reader.GetInt64(28),
        reader.GetInt32(29),
        reader.IsDBNull(30) ? null : reader.GetDouble(30),
        reader.IsDBNull(31) ? null : reader.GetInt32(31),
        reader.IsDBNull(32) ? null : reader.GetString(32),
        reader.IsDBNull(33) ? null : reader.GetInt64(33),
        reader.IsDBNull(34) ? null : reader.GetString(34),
        reader.IsDBNull(35) ? null : reader.GetString(35),
        reader.IsDBNull(36) ? null : reader.GetString(36));

    /// <summary>Loads distinct albums referenced by the specified track identifiers.</summary>
    /// <param name="ids">Track identifiers.</param>
    /// <returns>Matching albums ordered by title.</returns>
    public List<AlbumInfo> GetAlbumsByTrackIds(IEnumerable<long> ids)
    {
        var idList = ids.ToList();
        if (idList.Count == 0)
            return [];
        using var cmd = _conn.CreateCommand();
        var parameters = idList.Select((id, i) => { var name = $"$id{i}"; Add(cmd, name, id); return name; }).ToList();
        cmd.CommandText = $"""
            SELECT al.id, al.title, ar.name,
                   CASE WHEN al.year = 0 THEN NULL ELSE al.year END,
                   aw.thumb_320_path, aw.thumb_96_path, al.is_favorite,
                   MAX(t.added_at)
            FROM tracks t
            JOIN albums al ON al.id = t.album_id
            LEFT JOIN artists ar ON ar.id = al.artist_id
            LEFT JOIN artworks aw ON aw.id = al.artwork_id
            WHERE t.id IN ({string.Join(", ", parameters)})
            GROUP BY al.id
            ORDER BY al.title COLLATE NOCASE;
            """;
        using var reader = cmd.ExecuteReader();
        var result = new List<AlbumInfo>();
        while (reader.Read())
            result.Add(new AlbumInfo(
                reader.GetInt64(0), reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetInt32(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetInt32(6) != 0,
                AddedAt: reader.GetInt64(7)));
        return result;
    }

    public List<ArtistInfo> GetArtistsByTrackIds(IEnumerable<long> ids)
    {
        var idList = ids.ToList();
        if (idList.Count == 0)
            return [];
        using var cmd = _conn.CreateCommand();
        var parameters = idList.Select((id, i) => { var name = $"$id{i}"; Add(cmd, name, id); return name; }).ToList();
        cmd.CommandText = $"""
            SELECT DISTINCT ar.id, ar.name, ar.is_favorite, NULL AS biography, ar.image_path,
                            ar.profile_source_url, ar.profile_language, ar.profile_fetched_at,
                            ar.image_is_manual
            FROM tracks t
            JOIN artists ar ON ar.id = t.artist_id
            WHERE t.id IN ({string.Join(", ", parameters)})
            ORDER BY ar.name COLLATE NOCASE;
            """;
        using var reader = cmd.ExecuteReader();
        var result = new List<ArtistInfo>();
        while (reader.Read())
            result.Add(MapArtistInfo(reader));
        return result;
    }

    /// <summary>Maps each specified track identifier to its assigned album identifier.</summary>
    /// <param name="ids">Track identifiers.</param>
    /// <returns>A mapping for tracks that currently reference an album.</returns>
    public Dictionary<long, long> GetAlbumIdsByTrackIds(IEnumerable<long> ids)
    {
        var idList = ids.ToList();
        if (idList.Count == 0)
            return [];

        using var cmd = _conn.CreateCommand();
        var parameters = idList.Select((id, i) => { var name = $"$id{i}"; Add(cmd, name, id); return name; }).ToList();
        cmd.CommandText = $"""
            SELECT t.id, al.id
            FROM tracks t
            JOIN albums al ON al.id = t.album_id
            WHERE t.id IN ({string.Join(", ", parameters)});
            """;
        using var reader = cmd.ExecuteReader();
        var result = new Dictionary<long, long>();
        while (reader.Read())
            result[reader.GetInt64(0)] = reader.GetInt64(1);
        return result;
    }

    public Dictionary<long, long> GetArtistIdsByTrackIds(IEnumerable<long> ids)
    {
        var idList = ids.ToList();
        if (idList.Count == 0)
            return [];

        using var cmd = _conn.CreateCommand();
        var parameters = idList.Select((id, i) => { var name = $"$id{i}"; Add(cmd, name, id); return name; }).ToList();
        cmd.CommandText = $"""
            SELECT t.id, ar.id
            FROM tracks t
            JOIN artists ar ON ar.id = t.artist_id
            WHERE t.id IN ({string.Join(", ", parameters)});
            """;
        using var reader = cmd.ExecuteReader();
        var result = new Dictionary<long, long>();
        while (reader.Read())
            result[reader.GetInt64(0)] = reader.GetInt64(1);
        return result;
    }

    /// <summary>Maps each specified track identifier to its album artist identifier.</summary>
    /// <param name="ids">Track identifiers.</param>
    /// <returns>A mapping for tracks whose album currently references an artist.</returns>
    public Dictionary<long, long> GetAlbumArtistIdsByTrackIds(IEnumerable<long> ids)
    {
        var idList = ids.ToList();
        if (idList.Count == 0)
            return [];

        using var cmd = _conn.CreateCommand();
        var parameters = idList.Select((id, i) => { var name = $"$id{i}"; Add(cmd, name, id); return name; }).ToList();
        cmd.CommandText = $"""
            SELECT t.id, al.artist_id
            FROM tracks t
            JOIN albums al ON al.id = t.album_id
            WHERE t.id IN ({string.Join(", ", parameters)})
              AND al.artist_id IS NOT NULL;
            """;
        using var reader = cmd.ExecuteReader();
        var result = new Dictionary<long, long>();
        while (reader.Read())
            result[reader.GetInt64(0)] = reader.GetInt64(1);
        return result;
    }

    public (long Id, bool IsFavorite)? GetTrackIdAndFavorite(string path)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT id, is_favorite FROM tracks WHERE path = $path LIMIT 1;";
        Add(cmd, "$path", path);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        return (reader.GetInt64(0), reader.GetInt32(1) != 0);
    }

    public (long? ArtistId, long? AlbumId) GetTrackNavigationIds(string path)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT artist_id, album_id
            FROM tracks
            WHERE path = $path
            LIMIT 1;
            """;
        Add(cmd, "$path", path);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return (null, null);
        return (
            reader.IsDBNull(0) ? null : reader.GetInt64(0),
            reader.IsDBNull(1) ? null : reader.GetInt64(1));
    }

    public long? GetAlbumArtistId(long albumId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT artist_id FROM albums WHERE id = $id LIMIT 1;";
        Add(cmd, "$id", albumId);
        var result = cmd.ExecuteScalar();
        return result is null or DBNull ? null : Convert.ToInt64(result);
    }

    public void SetTrackFavorite(long id, bool value) => SetFavorite("tracks", id, value);
    public void SetArtistFavorite(long id, bool value) => SetFavorite("artists", id, value);
    public void SetAlbumFavorite(long id, bool value) => SetFavorite("albums", id, value);

    /// <summary>Stores a personal zero-to-five-star rating for a track.</summary>
    /// <param name="trackId">Database track identifier.</param>
    /// <param name="rating">Rating from zero (unrated) through five.</param>
    public void SetTrackUserRating(long trackId, int rating)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rating, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rating, 5);
        if (string.Equals(ActiveProfileId, "standard", StringComparison.Ordinal))
        {
            using var command = _conn.CreateCommand();
            command.CommandText = "UPDATE tracks SET user_rating = $rating WHERE id = $id;";
            Add(command, "$rating", rating);
            Add(command, "$id", trackId);
            command.ExecuteNonQuery();
        }
        using var profile = _conn.CreateCommand();
        profile.CommandText = """
            INSERT INTO profile_track_state(profile_id, track_id, user_rating)
            VALUES ($profile, $id, $rating)
            ON CONFLICT(profile_id, track_id) DO UPDATE SET user_rating = excluded.user_rating;
            """;
        Add(profile, "$profile", ActiveProfileId);
        Add(profile, "$id", trackId);
        Add(profile, "$rating", rating);
        profile.ExecuteNonQuery();
    }

    /// <summary>
    /// Stores the last playback position of one track for the active profile so
    /// another device can resume it. Values at or below zero clear the entry.
    /// </summary>
    /// <param name="trackId">Database track identifier.</param>
    /// <param name="positionSeconds">Position in seconds.</param>
    public void SaveProfileTrackPosition(long trackId, double positionSeconds)
    {
        if (double.IsNaN(positionSeconds) || double.IsInfinity(positionSeconds) || positionSeconds <= 0)
        {
            ClearProfileTrackPosition(trackId);
            return;
        }

        using var command = _conn.CreateCommand();
        command.CommandText = """
            INSERT INTO profile_track_position(profile_id, track_id, position_seconds, updated_at)
            VALUES ($profile, $id, $position, $updated)
            ON CONFLICT(profile_id, track_id) DO UPDATE SET
                position_seconds = excluded.position_seconds,
                updated_at = excluded.updated_at;
            """;
        Add(command, "$profile", ActiveProfileId);
        Add(command, "$id", trackId);
        Add(command, "$position", positionSeconds);
        Add(command, "$updated", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        command.ExecuteNonQuery();
    }

    /// <summary>Removes the stored playback position of one track for the active profile.</summary>
    /// <param name="trackId">Database track identifier.</param>
    public void ClearProfileTrackPosition(long trackId)
    {
        using var command = _conn.CreateCommand();
        command.CommandText =
            "DELETE FROM profile_track_position WHERE profile_id = $profile AND track_id = $id;";
        Add(command, "$profile", ActiveProfileId);
        Add(command, "$id", trackId);
        command.ExecuteNonQuery();
    }

    /// <summary>Returns the stored playback position of one track for the active profile.</summary>
    /// <param name="trackId">Database track identifier.</param>
    /// <returns>The stored position in seconds, or <see langword="null"/> when none exists.</returns>
    public double? GetProfileTrackPosition(long trackId)
    {
        using var command = _conn.CreateCommand();
        command.CommandText =
            "SELECT position_seconds FROM profile_track_position WHERE profile_id = $profile AND track_id = $id;";
        Add(command, "$profile", ActiveProfileId);
        Add(command, "$id", trackId);
        var value = command.ExecuteScalar();
        return value is null or DBNull ? null : Convert.ToDouble(value);
    }

    /// <summary>Stores a personal favorite state for several tracks in one transaction.</summary>
    /// <param name="trackIds">Database track identifiers.</param>
    /// <param name="value">Requested favorite state.</param>
    /// <returns>The number of distinct track identifiers processed.</returns>
    public int SetTrackFavorites(IReadOnlyCollection<long> trackIds, bool value)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        var ids = trackIds.Distinct().ToList();
        if (ids.Count == 0)
            return 0;

        using var transaction = _conn.BeginTransaction();
        using (var command = _conn.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO profile_track_state(profile_id, track_id, is_favorite)
                VALUES ($profile, $id, $value)
                ON CONFLICT(profile_id, track_id) DO UPDATE SET is_favorite = excluded.is_favorite;
                """;
            Add(command, "$profile", ActiveProfileId);
            Add(command, "$value", value ? 1 : 0);
            var idParameter = command.Parameters.AddWithValue("$id", 0L);
            foreach (var trackId in ids)
            {
                idParameter.Value = trackId;
                command.ExecuteNonQuery();
            }
        }

        if (string.Equals(ActiveProfileId, "standard", StringComparison.Ordinal))
        {
            using var tracks = _conn.CreateCommand();
            tracks.Transaction = transaction;
            tracks.CommandText = "UPDATE tracks SET is_favorite = $value WHERE id = $id;";
            Add(tracks, "$value", value ? 1 : 0);
            var idParameter = tracks.Parameters.AddWithValue("$id", 0L);
            foreach (var trackId in ids)
            {
                idParameter.Value = trackId;
                tracks.ExecuteNonQuery();
            }
        }

        transaction.Commit();
        return ids.Count;
    }

    /// <summary>Stores a personal zero-to-five-star rating for several tracks in one transaction.</summary>
    /// <param name="trackIds">Database track identifiers.</param>
    /// <param name="rating">Rating from zero (unrated) through five.</param>
    /// <returns>The number of distinct track identifiers processed.</returns>
    public int SetTrackUserRatings(IReadOnlyCollection<long> trackIds, int rating)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        ArgumentOutOfRangeException.ThrowIfLessThan(rating, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rating, 5);
        var ids = trackIds.Distinct().ToList();
        if (ids.Count == 0)
            return 0;

        using var transaction = _conn.BeginTransaction();
        using (var command = _conn.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO profile_track_state(profile_id, track_id, user_rating)
                VALUES ($profile, $id, $rating)
                ON CONFLICT(profile_id, track_id) DO UPDATE SET user_rating = excluded.user_rating;
                """;
            Add(command, "$profile", ActiveProfileId);
            Add(command, "$rating", rating);
            var idParameter = command.Parameters.AddWithValue("$id", 0L);
            foreach (var trackId in ids)
            {
                idParameter.Value = trackId;
                command.ExecuteNonQuery();
            }
        }

        if (string.Equals(ActiveProfileId, "standard", StringComparison.Ordinal))
        {
            using var tracks = _conn.CreateCommand();
            tracks.Transaction = transaction;
            tracks.CommandText = "UPDATE tracks SET user_rating = $rating WHERE id = $id;";
            Add(tracks, "$rating", rating);
            var idParameter = tracks.Parameters.AddWithValue("$id", 0L);
            foreach (var trackId in ids)
            {
                idParameter.Value = trackId;
                tracks.ExecuteNonQuery();
            }
        }

        transaction.Commit();
        return ids.Count;
    }

    /// <summary>
    /// Sets the genre of several tracks in one transaction. The value is stored as a
    /// library-only override keyed by stable track path, so later scans reapply it
    /// and the source media files are never modified. An empty value removes the
    /// override and clears the stored genre, so the next scan restores the embedded
    /// value.
    /// </summary>
    /// <param name="trackIds">Database track identifiers.</param>
    /// <param name="genre">Replacement genre, or <see langword="null"/>/empty to clear it.</param>
    /// <returns>The number of distinct track identifiers processed.</returns>
    public int SetTrackGenres(IReadOnlyCollection<long> trackIds, string? genre)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        var ids = trackIds.Distinct().ToList();
        if (ids.Count == 0)
            return 0;

        var trimmed = TrimToNull(genre);
        using var transaction = _conn.BeginTransaction();

        // Resolve the stable paths first: the override is keyed by path so it also
        // covers virtual cue:// and mka://chapter/ tracks.
        var paths = new List<(long Id, string Path)>(ids.Count);
        using (var lookup = _conn.CreateCommand())
        {
            lookup.Transaction = transaction;
            lookup.CommandText = "SELECT path FROM tracks WHERE id = $id;";
            var idParameter = lookup.Parameters.AddWithValue("$id", 0L);
            foreach (var trackId in ids)
            {
                idParameter.Value = trackId;
                if (lookup.ExecuteScalar() is string path)
                    paths.Add((trackId, path));
            }
        }

        using (var overrideCommand = _conn.CreateCommand())
        {
            overrideCommand.Transaction = transaction;
            overrideCommand.CommandText = trimmed is null
                ? "DELETE FROM track_genre_overrides WHERE path = $path;"
                : """
                    INSERT INTO track_genre_overrides(path, genre)
                    VALUES ($path, $genre)
                    ON CONFLICT(path) DO UPDATE SET genre = excluded.genre;
                    """;
            if (trimmed is not null)
                Add(overrideCommand, "$genre", trimmed);
            var pathParameter = overrideCommand.Parameters.AddWithValue("$path", string.Empty);
            foreach (var (_, path) in paths)
            {
                pathParameter.Value = path;
                overrideCommand.ExecuteNonQuery();
            }
        }

        using (var tracks = _conn.CreateCommand())
        {
            tracks.Transaction = transaction;
            tracks.CommandText = "UPDATE tracks SET genre = $genre WHERE id = $id;";
            Add(tracks, "$genre", trimmed);
            var idParameter = tracks.Parameters.AddWithValue("$id", 0L);
            foreach (var (id, _) in paths)
            {
                idParameter.Value = id;
                tracks.ExecuteNonQuery();
            }
        }

        transaction.Commit();

        var overrides = GetTrackGenreOverrides();
        foreach (var (_, path) in paths)
        {
            if (trimmed is null)
                overrides.Remove(path);
            else
                overrides[path] = trimmed;
        }
        return paths.Count;
    }

    /// <summary>Gets personal and cached community rating data for a track.</summary>
    /// <param name="trackId">Database track identifier.</param>
    /// <returns>The stored rating data, or <see langword="null"/> when the track does not exist.</returns>
    public TrackRatingInfo? GetTrackRating(long trackId)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = """
            SELECT id, COALESCE((SELECT ps.user_rating FROM profile_track_state ps
                                WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), user_rating),
                   musicbrainz_track_id, musicbrainz_rating,
                   musicbrainz_rating_votes, musicbrainz_rating_fetched_at
            FROM tracks WHERE id = $id LIMIT 1;
            """;
        Add(command, "$id", trackId);
        Add(command, "$profile", ActiveProfileId);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new TrackRatingInfo(
                reader.GetInt64(0),
                reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetDouble(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetInt64(5))
            : null;
    }

    /// <summary>Stores a resolved recording MBID and its cached MusicBrainz community rating.</summary>
    /// <param name="trackId">Database track identifier.</param>
    /// <param name="recordingMbid">Resolved MusicBrainz recording identifier.</param>
    /// <param name="rating">Community rating on a zero-to-five scale, or <see langword="null"/>.</param>
    /// <param name="votes">Number of votes, or <see langword="null"/>.</param>
    /// <param name="fetchedAt">Lookup timestamp in Unix seconds.</param>
    /// <param name="genresJson">JSON array of supplemental genres.</param>
    /// <param name="tagsJson">JSON array of positively voted supplemental tags.</param>
    public void SetTrackMusicBrainzRating(
        long trackId,
        string recordingMbid,
        double? rating,
        int? votes,
        long fetchedAt,
        string? genresJson = null,
        string? tagsJson = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recordingMbid);
        using var command = _conn.CreateCommand();
        command.CommandText = """
            UPDATE tracks
            SET musicbrainz_track_id = $mbid,
                musicbrainz_rating = $rating,
                musicbrainz_rating_votes = $votes,
                musicbrainz_rating_fetched_at = $fetched_at,
                musicbrainz_genres = COALESCE($genres, musicbrainz_genres),
                musicbrainz_tags = COALESCE($tags, musicbrainz_tags)
            WHERE id = $id;
            """;
        Add(command, "$mbid", recordingMbid);
        Add(command, "$rating", (object?)rating ?? DBNull.Value);
        Add(command, "$votes", (object?)votes ?? DBNull.Value);
        Add(command, "$fetched_at", fetchedAt);
        Add(command, "$genres", (object?)genresJson ?? DBNull.Value);
        Add(command, "$tags", (object?)tagsJson ?? DBNull.Value);
        Add(command, "$id", trackId);
        command.ExecuteNonQuery();
    }

    /// <summary>Records a completed MusicBrainz lookup that did not resolve a recording.</summary>
    /// <param name="trackId">Database track identifier.</param>
    /// <param name="fetchedAt">Lookup timestamp in Unix seconds.</param>
    public void SetTrackMusicBrainzLookupAttempt(long trackId, long fetchedAt)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = "UPDATE tracks SET musicbrainz_rating_fetched_at = $fetched_at WHERE id = $id;";
        Add(command, "$fetched_at", fetchedAt);
        Add(command, "$id", trackId);
        command.ExecuteNonQuery();
    }

    /// <summary>Gets cached artwork file paths for an album.</summary>
    /// <param name="albumId">Album identifier.</param>
    /// <returns>Cached artwork paths, or <see langword="null"/> when the album has no artwork row.</returns>
    public ArtworkPaths? GetArtworkPathsByAlbumId(long albumId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT aw.original_path, aw.thumb_96_path, aw.thumb_320_path
            FROM albums al
            LEFT JOIN artworks aw ON aw.id = al.artwork_id
            WHERE al.id = $album_id
            LIMIT 1;
            """;
        Add(cmd, "$album_id", albumId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() && !reader.IsDBNull(0)
            ? new ArtworkPaths(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2))
            : null;
    }

    /// <summary>Ensures cached artwork files exist for an album and returns their paths.</summary>
    /// <param name="albumId">Album identifier.</param>
    /// <returns>Cached artwork paths, or <see langword="null"/> when the album has no artwork payload.</returns>
    public ArtworkPaths? EnsureArtworkFilesForAlbum(long albumId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT aw.id, aw.content_hash, aw.mime_type, aw.data, aw.original_path, aw.thumb_96_path, aw.thumb_320_path
            FROM albums al
            LEFT JOIN artworks aw ON aw.id = al.artwork_id
            WHERE al.id = $album_id
            LIMIT 1;
            """;
        Add(cmd, "$album_id", albumId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read() || reader.IsDBNull(0) || reader.IsDBNull(3))
            return null;

        var artworkId = reader.GetInt64(0);
        var hash = reader.GetString(1);
        var mimeType = reader.IsDBNull(2) ? null : reader.GetString(2);
        var data = (byte[])reader.GetValue(3);
        var original = reader.IsDBNull(4) ? null : reader.GetString(4);
        var thumb96 = reader.IsDBNull(5) ? null : reader.GetString(5);
        var thumb320 = reader.IsDBNull(6) ? null : reader.GetString(6);
        reader.Close();

        if (File.Exists(original) && File.Exists(thumb96) && File.Exists(thumb320))
            return new ArtworkPaths(original, thumb96, thumb320);

        var files = ArtworkCache.EnsureFiles(hash, data, mimeType);
        using var update = _conn.CreateCommand();
        update.CommandText = """
            UPDATE artworks
            SET original_path = $original,
                thumb_96_path = $thumb96,
                thumb_320_path = $thumb320
            WHERE id = $id;
            """;
        Add(update, "$original", files.OriginalPath);
        Add(update, "$thumb96", files.Thumb96Path);
        Add(update, "$thumb320", files.Thumb320Path);
        Add(update, "$id", artworkId);
        update.ExecuteNonQuery();

        return new ArtworkPaths(files.OriginalPath, files.Thumb96Path, files.Thumb320Path);
    }

    /// <summary>Gets cached artwork file paths for a track's album.</summary>
    /// <param name="path">Track path.</param>
    /// <returns>Cached artwork paths, or <see langword="null"/> when the track or album has no artwork row.</returns>
    public ArtworkPaths? GetArtworkPathsByTrackPath(string path)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT aw.original_path, aw.thumb_96_path, aw.thumb_320_path
            FROM tracks t
            LEFT JOIN albums al ON al.id = t.album_id
            LEFT JOIN artworks aw ON aw.id = al.artwork_id
            WHERE t.path = $path
            LIMIT 1;
            """;
        Add(cmd, "$path", path);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new ArtworkPaths(
                reader.IsDBNull(0) ? null : reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2))
            : null;
    }

    /// <summary>Nur path/file_name/title/disc_number/track_number – kein BLOB, keine Texte.</summary>
    public List<TrackLite> GetTracksLite()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText =
            "SELECT path, COALESCE(source_path, path), file_name, title, disc_number, track_number FROM tracks ORDER BY COALESCE(source_path, path), track_number;";
        using var reader = cmd.ExecuteReader();
        var result = new List<TrackLite>();
        while (reader.Read())
            result.Add(new TrackLite(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : (int?)reader.GetInt64(4),
                reader.IsDBNull(5) ? null : (int?)reader.GetInt64(5)));
        return result;
    }

    /// <summary>Tracks direkt in <paramref name="dirPath"/> (ohne Unterordner), sortiert nach Disc/Track/Dateiname.</summary>
    public List<TrackLite> GetTracksByDirectory(string dirPath)
    {
        var prefix = dirPath.TrimEnd(
            System.IO.Path.DirectorySeparatorChar,
            System.IO.Path.AltDirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        using var cmd = _conn.CreateCommand();
        cmd.CommandText =
            "SELECT path, COALESCE(source_path, path), file_name, title, disc_number, track_number " +
            "FROM tracks WHERE COALESCE(source_path, path) LIKE $prefix || '%' " +
            "ORDER BY disc_number, track_number, file_name;";
        cmd.Parameters.AddWithValue("$prefix", prefix);
        using var reader = cmd.ExecuteReader();
        var result = new List<TrackLite>();
        while (reader.Read())
        {
            var path = reader.GetString(0);
            var sourcePath = reader.GetString(1);
            if (!string.Equals(System.IO.Path.GetDirectoryName(sourcePath), dirPath,
                               StringComparison.OrdinalIgnoreCase))
                continue;
            result.Add(new TrackLite(
                path,
                sourcePath,
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : (int?)reader.GetInt64(4),
                reader.IsDBNull(5) ? null : (int?)reader.GetInt64(5)));
        }
        return result;
    }

    /// <summary>Alle Track-Pfade rekursiv unterhalb von <paramref name="rootPath"/>, inkl. Unterordner.</summary>
    public List<string> GetTrackPathsUnderDirectory(string rootPath)
    {
        var prefix = rootPath.TrimEnd(
            System.IO.Path.DirectorySeparatorChar,
            System.IO.Path.AltDirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT path FROM tracks WHERE COALESCE(source_path, path) LIKE $prefix || '%' ORDER BY path;";
        cmd.Parameters.AddWithValue("$prefix", prefix);
        using var reader = cmd.ExecuteReader();
        var result = new List<string>();
        while (reader.Read())
            result.Add(reader.GetString(0));
        return result;
    }

    /// <summary>
    /// Gibt Pfad + modified_at aller bekannten Tracks zurück – effizient für Re-Scan-Erkennung.
    /// </summary>
    public Dictionary<string, long> GetPathTimestamps()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT path, modified_at FROM tracks WHERE cue_path IS NULL;";
        using var reader = cmd.ExecuteReader();
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
            result[reader.GetString(0)] = reader.GetInt64(1);
        return result;
    }

    /// <summary>Returns minimal track records required for library-root cleanup.</summary>
    /// <returns>Track records containing path, source path, duration, file size, modified time, and CUE segment fields.</returns>
    public List<TrackRecord> GetTrackCleanupRecords()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, path, COALESCE(source_path, path) AS source_path, duration,
                   file_size, modified_at, segment_start, segment_end
            FROM tracks;
            """;
        using var reader = cmd.ExecuteReader();
        var result = new List<TrackRecord>();
        while (reader.Read())
        {
            result.Add(new TrackRecord
            {
                Id = reader.GetInt64(reader.GetOrdinal("id")),
                Path = reader.GetString(reader.GetOrdinal("path")),
                SourcePath = reader.GetString(reader.GetOrdinal("source_path")),
                Duration = NullableDouble(reader, "duration"),
                FileSize = NullableLong(reader, "file_size"),
                ModifiedAt = reader.GetInt64(reader.GetOrdinal("modified_at")),
                SegmentStart = NullableDouble(reader, "segment_start"),
                SegmentEnd = NullableDouble(reader, "segment_end")
            });
        }

        return result;
    }

    public int CountByDirectory(string rootPath)
    {
        var prefix = rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                     + Path.DirectorySeparatorChar;
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM tracks WHERE COALESCE(source_path, path) LIKE $prefix || '%';";
        cmd.Parameters.AddWithValue("$prefix", prefix);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>Deletes a track by absolute path.</summary>
    /// <param name="path">Absolute audio-file path.</param>
    /// <returns><see langword="true"/> when a database row was removed.</returns>
    public bool Delete(string path)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "DELETE FROM tracks WHERE path = $path;";
        cmd.Parameters.AddWithValue("$path", path);
        return cmd.ExecuteNonQuery() > 0;
    }

    public int DeleteCueTracks(string cuePath, IReadOnlyCollection<string>? exceptPaths = null)
    {
        using var cmd = _conn.CreateCommand();
        var exclusion = string.Empty;
        if (exceptPaths is { Count: > 0 })
        {
            var parameters = exceptPaths.Select((path, index) =>
            {
                var name = $"$keep{index}";
                Add(cmd, name, path);
                return name;
            }).ToList();
            exclusion = $" AND path NOT IN ({string.Join(", ", parameters)})";
        }
        cmd.CommandText = $"DELETE FROM tracks WHERE cue_path = $cue_path{exclusion};";
        Add(cmd, "$cue_path", cuePath);
        return cmd.ExecuteNonQuery();
    }

    public List<string> GetTrackPathsByCue(string cuePath)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT path FROM tracks WHERE cue_path = $cue_path;";
        Add(cmd, "$cue_path", cuePath);
        using var reader = cmd.ExecuteReader();
        var result = new List<string>();
        while (reader.Read())
            result.Add(reader.GetString(0));
        return result;
    }

    public string? GetSourcePath(string path)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(source_path, path) FROM tracks WHERE path = $path LIMIT 1;";
        Add(cmd, "$path", path);
        return cmd.ExecuteScalar() as string;
    }

    public List<string> GetCuePathsForSource(string sourcePath)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT DISTINCT cue_path
            FROM tracks
            WHERE source_path = $source_path AND cue_path IS NOT NULL;
            """;
        Add(cmd, "$source_path", sourcePath);
        using var reader = cmd.ExecuteReader();
        var result = new List<string>();
        while (reader.Read())
            result.Add(reader.GetString(0));
        return result;
    }

    // ------------------------------------------------------------------
    // Schema
    // ------------------------------------------------------------------

    private void ApplyPragmas()
    {
        Execute("PRAGMA journal_mode = WAL;");
        Execute("PRAGMA synchronous  = NORMAL;");
        Execute("PRAGMA foreign_keys = ON;");
        Execute("PRAGMA temp_store   = MEMORY;");
    }

    private void EnsureSchema()
    {
        using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: tracks table/indexes"))
        {
            Execute("""
            CREATE TABLE IF NOT EXISTS tracks (
                -- Primärschlüssel
                id                      INTEGER PRIMARY KEY AUTOINCREMENT,

                -- Dateisystem
                path                    TEXT    NOT NULL UNIQUE,
                file_name               TEXT    NOT NULL,
                file_size               INTEGER,
                modified_at             INTEGER NOT NULL,
                added_at                INTEGER NOT NULL,

                -- Technische Audio-Metadaten
                format                  TEXT,
                duration                REAL,
                sample_rate             INTEGER,
                bit_depth               INTEGER,
                channels                INTEGER,
                bitrate                 INTEGER,
                is_lossless             INTEGER NOT NULL DEFAULT 0,
                is_dsd                  INTEGER NOT NULL DEFAULT 0,
                dsd_rate                INTEGER,

                -- ID3 / Allgemeine Tags
                title                   TEXT,
                sort_title              TEXT,
                artist                  TEXT,
                sort_artist             TEXT,
                album_artist            TEXT,
                sort_album_artist       TEXT,
                album                   TEXT,
                sort_album              TEXT,
                genre                   TEXT,
                year                    INTEGER,
                date                    TEXT,
                track_number            INTEGER,
                track_total             INTEGER,
                disc_number             INTEGER,
                disc_total              INTEGER,
                composer                TEXT,
                conductor               TEXT,
                lyricist                TEXT,
                lyrics                  TEXT,
                downloaded_lyrics       TEXT,
                synced_lyrics           TEXT,
                lyrics_source           TEXT,
                lyrics_fetched_at       INTEGER,
                comment                 TEXT,
                copyright               TEXT,
                publisher               TEXT,
                encoded_by              TEXT,
                encoding_settings       TEXT,
                bpm                     INTEGER,
                compilation             INTEGER NOT NULL DEFAULT 0,
                isrc                    TEXT,
                language                TEXT,
                mood                    TEXT,
                replay_gain_track       TEXT,
                replay_gain_album       TEXT,

                -- MusicBrainz / AcoustID
                musicbrainz_track_id    TEXT,
                musicbrainz_release_id  TEXT,
                musicbrainz_artist_id   TEXT,
                acoustid_fingerprint    TEXT,
                user_rating             INTEGER NOT NULL DEFAULT 0,
                musicbrainz_rating      REAL,
                musicbrainz_rating_votes INTEGER,
                musicbrainz_rating_fetched_at INTEGER,
                musicbrainz_genres       TEXT,
                musicbrainz_tags         TEXT,
                album_artist_inferred   INTEGER NOT NULL DEFAULT 0,

                -- Cover Art
                has_cover               INTEGER NOT NULL DEFAULT 0,
                cover_mime_type         TEXT,
                cover_data              BLOB,
                artist_id               INTEGER REFERENCES artists(id),
                album_id                INTEGER REFERENCES albums(id),
                is_favorite             INTEGER NOT NULL DEFAULT 0
            );

            CREATE INDEX IF NOT EXISTS idx_tracks_artist         ON tracks (artist);
            CREATE INDEX IF NOT EXISTS idx_tracks_album_artist   ON tracks (album_artist);
            CREATE INDEX IF NOT EXISTS idx_tracks_album          ON tracks (album);
            CREATE INDEX IF NOT EXISTS idx_tracks_genre          ON tracks (genre);
            CREATE INDEX IF NOT EXISTS idx_tracks_year           ON tracks (year);
            CREATE INDEX IF NOT EXISTS idx_tracks_title          ON tracks (title);
            CREATE INDEX IF NOT EXISTS idx_tracks_format         ON tracks (format);
            CREATE INDEX IF NOT EXISTS idx_tracks_modified_at    ON tracks (modified_at);
            """);
        }

        using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: tracks compatibility columns"))
        {
            EnsureColumn("tracks", "artist_id", "INTEGER REFERENCES artists(id)");
            EnsureColumn("tracks", "album_id", "INTEGER REFERENCES albums(id)");
            EnsureColumn("tracks", "is_favorite", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn("tracks", "source_path", "TEXT");
            EnsureColumn("tracks", "cue_path", "TEXT");
            EnsureColumn("tracks", "segment_start", "REAL");
            EnsureColumn("tracks", "segment_end", "REAL");
            Execute("UPDATE tracks SET source_path = path WHERE source_path IS NULL OR source_path = '';");
            Execute("CREATE INDEX IF NOT EXISTS idx_tracks_source_path ON tracks (source_path);");
            Execute("CREATE INDEX IF NOT EXISTS idx_tracks_cue_path ON tracks (cue_path);");
            EnsureColumn("tracks", "downloaded_lyrics", "TEXT");
            EnsureColumn("tracks", "synced_lyrics", "TEXT");
            EnsureColumn("tracks", "lyrics_source", "TEXT");
            EnsureColumn("tracks", "lyrics_fetched_at", "INTEGER");
            EnsureColumn("tracks", "album_artist_inferred", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn("tracks", "user_rating", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn("tracks", "musicbrainz_rating", "REAL");
            EnsureColumn("tracks", "musicbrainz_rating_votes", "INTEGER");
            EnsureColumn("tracks", "musicbrainz_rating_fetched_at", "INTEGER");
            EnsureColumn("tracks", "musicbrainz_genres", "TEXT");
            EnsureColumn("tracks", "musicbrainz_tags", "TEXT");
        }

        using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: core tables/indexes"))
        {
            Execute("""
            CREATE TABLE IF NOT EXISTS artists (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                name        TEXT NOT NULL UNIQUE COLLATE NOCASE,
                is_favorite INTEGER NOT NULL DEFAULT 0,
                biography TEXT,
                image_path TEXT,
                image_is_manual INTEGER NOT NULL DEFAULT 0,
                profile_source_url TEXT,
                profile_language TEXT,
                profile_fetched_at INTEGER,
                musicbrainz_artist_id TEXT
            );

            CREATE TABLE IF NOT EXISTS artist_aliases (
                alias_key TEXT PRIMARY KEY,
                artist_id INTEGER NOT NULL REFERENCES artists(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS artworks (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                content_hash TEXT NOT NULL UNIQUE,
                mime_type    TEXT,
                data         BLOB NOT NULL,
                original_path TEXT,
                thumb_96_path TEXT,
                thumb_320_path TEXT
            );

            CREATE TABLE IF NOT EXISTS albums (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                title       TEXT NOT NULL,
                source_directory TEXT NOT NULL DEFAULT '',
                artist_id   INTEGER REFERENCES artists(id),
                year        INTEGER,
                artwork_id  INTEGER REFERENCES artworks(id),
                is_favorite INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS favorites (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                target_type TEXT NOT NULL CHECK(target_type IN ('track','artist','album')),
                target_id   INTEGER NOT NULL,
                created_at  INTEGER NOT NULL,
                UNIQUE(target_type, target_id)
            );

            CREATE TABLE IF NOT EXISTS profile_track_state (
                profile_id TEXT NOT NULL,
                track_id INTEGER NOT NULL REFERENCES tracks(id) ON DELETE CASCADE,
                is_favorite INTEGER NOT NULL DEFAULT 0,
                user_rating INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY(profile_id, track_id)
            );

            CREATE TABLE IF NOT EXISTS profile_artist_state (
                profile_id TEXT NOT NULL,
                artist_id INTEGER NOT NULL REFERENCES artists(id) ON DELETE CASCADE,
                is_favorite INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY(profile_id, artist_id)
            );

            CREATE TABLE IF NOT EXISTS profile_album_state (
                profile_id TEXT NOT NULL,
                album_id INTEGER NOT NULL REFERENCES albums(id) ON DELETE CASCADE,
                is_favorite INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY(profile_id, album_id)
            );

            CREATE TABLE IF NOT EXISTS profile_track_position (
                profile_id TEXT NOT NULL,
                track_id INTEGER NOT NULL REFERENCES tracks(id) ON DELETE CASCADE,
                position_seconds REAL NOT NULL DEFAULT 0,
                updated_at INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY(profile_id, track_id)
            );


            CREATE TABLE IF NOT EXISTS play_history (
                id               INTEGER PRIMARY KEY AUTOINCREMENT,
                profile_id       TEXT NOT NULL DEFAULT 'standard',
                track_id         INTEGER REFERENCES tracks(id) ON DELETE SET NULL,
                path             TEXT NOT NULL,
                started_at       INTEGER NOT NULL,
                ended_at         INTEGER,
                duration_seconds REAL,
                position_seconds REAL,
                completed        INTEGER NOT NULL DEFAULT 0,
                media_type       TEXT NOT NULL DEFAULT 'track',
                title            TEXT,
                subtitle         TEXT,
                album            TEXT,
                external_id      TEXT
            );

            CREATE INDEX IF NOT EXISTS idx_albums_artist        ON albums (artist_id);
            CREATE INDEX IF NOT EXISTS idx_artist_aliases_artist ON artist_aliases (artist_id);
            CREATE INDEX IF NOT EXISTS idx_tracks_artist_id     ON tracks (artist_id);
            CREATE INDEX IF NOT EXISTS idx_tracks_album_id      ON tracks (album_id);
            CREATE INDEX IF NOT EXISTS idx_tracks_album_added   ON tracks (album_id, added_at DESC);
            CREATE INDEX IF NOT EXISTS idx_play_history_track   ON play_history (track_id, started_at DESC);
            CREATE INDEX IF NOT EXISTS idx_play_history_started ON play_history (started_at DESC);

            CREATE TABLE IF NOT EXISTS app_meta (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS track_title_overrides (
                path  TEXT PRIMARY KEY,
                title TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS track_genre_overrides (
                path  TEXT PRIMARY KEY,
                genre TEXT NOT NULL
            );


            CREATE TABLE IF NOT EXISTS track_metadata_overrides (
                path TEXT PRIMARY KEY,
                title TEXT,
                artist TEXT,
                album_artist TEXT,
                album TEXT,
                track_number INTEGER,
                track_total INTEGER,
                disc_number INTEGER,
                disc_total INTEGER,
                musicbrainz_track_id TEXT,
                musicbrainz_release_id TEXT,
                musicbrainz_artist_id TEXT
            );

            CREATE TABLE IF NOT EXISTS track_audio_features (
                track_id INTEGER PRIMARY KEY REFERENCES tracks(id) ON DELETE CASCADE,
                version INTEGER NOT NULL,
                energy REAL,
                brightness REAL,
                dynamics REAL,
                analyzed_at INTEGER NOT NULL
            );
            """);
            EnsureColumn("track_audio_features", "camelot_key", "TEXT");
        }

        using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: MusicBrainz rating lookup repair"))
            RepairUnreliableBatchedMusicBrainzRatingCache();
        using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: MusicBrainz genre enrichment"))
            InvalidateRatingsMissingMusicBrainzGenres();

        using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: legacy cache path migration"))
            MigrateLegacyCachePaths();

        using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: non-track compatibility columns"))
        {
            EnsureColumn("artists", "is_favorite", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn("artists", "biography", "TEXT");
            EnsureColumn("artists", "image_path", "TEXT");
            EnsureColumn("artists", "image_is_manual", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn("artists", "profile_source_url", "TEXT");
            EnsureColumn("artists", "profile_language", "TEXT");
            EnsureColumn("artists", "profile_fetched_at", "INTEGER");
            EnsureColumn("artists", "musicbrainz_artist_id", "TEXT");
            Execute("""
                CREATE INDEX IF NOT EXISTS idx_artists_musicbrainz_artist_id
                ON artists (musicbrainz_artist_id COLLATE NOCASE)
                WHERE musicbrainz_artist_id IS NOT NULL;
                """);
            EnsureColumn("albums", "is_favorite", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn("albums", "source_directory", "TEXT NOT NULL DEFAULT ''");
            EnsureColumn("artworks", "original_path", "TEXT");
            EnsureColumn("artworks", "thumb_96_path", "TEXT");
            EnsureColumn("artworks", "thumb_320_path", "TEXT");
            EnsureColumn("play_history", "media_type", "TEXT NOT NULL DEFAULT 'track'");
            EnsureColumn("play_history", "title", "TEXT");
            EnsureColumn("play_history", "subtitle", "TEXT");
            EnsureColumn("play_history", "album", "TEXT");
            EnsureColumn("play_history", "external_id", "TEXT");
            // Genre captured at playback time so genre statistics can include tracks
            // without a local library row (remote Orynivo Server and Plex tracks).
            EnsureColumn("play_history", "genre", "TEXT");
            EnsureColumn("play_history", "profile_id", "TEXT NOT NULL DEFAULT 'standard'");
        }

        // Older databases do not have play_history.profile_id until the
        // compatibility migration above has run; create this index afterwards.
        Execute("CREATE INDEX IF NOT EXISTS idx_play_history_profile_started ON play_history (profile_id, started_at DESC);");

        if (!string.Equals(GetMeta("normalized_library_v1"), "done", StringComparison.Ordinal))
        {
            using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: MigrateNormalizedLibrary"))
                MigrateNormalizedLibrary();
            SetMeta("normalized_library_v1", "done");
        }
        if (!string.Equals(GetMeta("album_disc_directory_identity_v1"), "done", StringComparison.Ordinal))
        {
            using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: RebuildAlbumsByPhysicalDirectory"))
                RebuildAlbumsByPhysicalDirectory();
            SetMeta("album_artist_rebuild_v1", "done");
            SetMeta("album_title_uniqueness_v1", "done");
            SetMeta("album_title_artist_identity_v1", "done");
            SetMeta("album_title_directory_identity_v1", "done");
            SetMeta("album_disc_directory_identity_v1", "done");
        }
        using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: album identity indexes"))
        {
            Execute("""
            DROP INDEX IF EXISTS idx_albums_title_artist_identity;
            CREATE UNIQUE INDEX IF NOT EXISTS idx_albums_title_directory_identity
            ON albums (title COLLATE NOCASE, source_directory COLLATE NOCASE);
            """);
        }
        if (!string.Equals(GetMeta("artwork_files_v1"), "done", StringComparison.Ordinal))
        {
            using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: MigrateArtworkFiles"))
                MigrateArtworkFiles();
            SetMeta("artwork_files_v1", "done");
        }
        var artworkRoot = AppPaths.GetDataPath("artworks");
        if (!string.Equals(GetMeta("artwork_files_root_v1"), artworkRoot, StringComparison.Ordinal))
        {
            using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: RepairArtworkFilesForCurrentRoot"))
                RepairArtworkFilesForCurrentRoot();
            SetMeta("artwork_files_root_v1", artworkRoot);
        }
        if (!string.Equals(GetMeta("trim_track_titles_v1"), "done", StringComparison.Ordinal))
        {
            using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: TrimExistingTrackTitles"))
                TrimExistingTrackTitles();
            SetMeta("trim_track_titles_v1", "done");
        }

        using (Orynivo.StartupDiagnostics.Time("AudioDatabase.EnsureSchema: playlists/radio/podcast tables"))
        {
            Execute("""
            CREATE TABLE IF NOT EXISTS playlists (
                id               INTEGER PRIMARY KEY AUTOINCREMENT,
                name             TEXT    NOT NULL,
                description      TEXT,
                created_at       INTEGER NOT NULL,
                modified_at      INTEGER NOT NULL,
                is_smart         INTEGER NOT NULL DEFAULT 0,
                filter_criteria  TEXT
            );

            CREATE TABLE IF NOT EXISTS playlist_tracks (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                playlist_id INTEGER NOT NULL REFERENCES playlists(id) ON DELETE CASCADE,
                track_id    INTEGER REFERENCES tracks(id) ON DELETE SET NULL,
                path        TEXT    NOT NULL,
                position    INTEGER NOT NULL,
                added_at    INTEGER NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_playlist_tracks_playlist ON playlist_tracks (playlist_id, position);
            CREATE INDEX IF NOT EXISTS idx_playlist_tracks_path     ON playlist_tracks (path);

            CREATE TABLE IF NOT EXISTS playback_queue (
                position   INTEGER PRIMARY KEY,
                path       TEXT    NOT NULL,
                is_current INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS radio_stations (
                id            INTEGER PRIMARY KEY AUTOINCREMENT,
                station_uuid  TEXT NOT NULL UNIQUE,
                name          TEXT NOT NULL,
                stream_url    TEXT NOT NULL,
                homepage      TEXT,
                favicon       TEXT,
                country_code  TEXT,
                codec         TEXT,
                bitrate       INTEGER NOT NULL DEFAULT 0,
                tags          TEXT,
                created_at    INTEGER NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_radio_stations_name
                ON radio_stations (name COLLATE NOCASE);

            CREATE TABLE IF NOT EXISTS podcasts (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                collection_id  INTEGER NOT NULL UNIQUE,
                name           TEXT NOT NULL,
                author         TEXT,
                feed_url       TEXT NOT NULL,
                artwork_url    TEXT,
                genre          TEXT,
                created_at     INTEGER NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_podcasts_name
                ON podcasts (name COLLATE NOCASE);

            CREATE TABLE IF NOT EXISTS podcast_episode_progress (
                podcast_id       INTEGER NOT NULL REFERENCES podcasts(id) ON DELETE CASCADE,
                episode_key      TEXT NOT NULL,
                position_seconds REAL NOT NULL DEFAULT 0,
                duration_seconds REAL,
                is_completed     INTEGER NOT NULL DEFAULT 0,
                updated_at       INTEGER NOT NULL,
                PRIMARY KEY (podcast_id, episode_key)
            );
            """);
            EnsureColumn("playlists", "is_smart",        "INTEGER NOT NULL DEFAULT 0");
            EnsureColumn("playlists", "filter_criteria",  "TEXT");
        }
    }

    // ------------------------------------------------------------------
    // Internetradio
    // ------------------------------------------------------------------

    public long SaveRadioStation(RadioBrowserStation station)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO radio_stations (
                station_uuid, name, stream_url, homepage, favicon,
                country_code, codec, bitrate, tags, created_at)
            VALUES (
                $uuid, $name, $url, $homepage, $favicon,
                $country, $codec, $bitrate, $tags, $created)
            ON CONFLICT(station_uuid) DO UPDATE SET
                name = excluded.name,
                stream_url = excluded.stream_url,
                homepage = excluded.homepage,
                favicon = excluded.favicon,
                country_code = excluded.country_code,
                codec = excluded.codec,
                bitrate = excluded.bitrate,
                tags = excluded.tags
            RETURNING id;
            """;
        Add(cmd, "$uuid", station.StationUuid);
        Add(cmd, "$name", station.Name);
        Add(cmd, "$url", station.StreamUrl);
        Add(cmd, "$homepage", station.Homepage);
        Add(cmd, "$favicon", station.Favicon);
        Add(cmd, "$country", station.CountryCode);
        Add(cmd, "$codec", station.Codec);
        Add(cmd, "$bitrate", station.Bitrate);
        Add(cmd, "$tags", station.Tags);
        Add(cmd, "$created", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        return (long)cmd.ExecuteScalar()!;
    }

    public List<RadioStationRecord> GetRadioStations()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, station_uuid, name, stream_url, homepage, favicon,
                   country_code, codec, bitrate, tags
            FROM radio_stations
            ORDER BY name COLLATE NOCASE;
            """;
        using var reader = cmd.ExecuteReader();
        var result = new List<RadioStationRecord>();
        while (reader.Read())
            result.Add(MapRadioStation(reader));
        return result;
    }

    public RadioStationRecord? GetRadioStation(long id)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, station_uuid, name, stream_url, homepage, favicon,
                   country_code, codec, bitrate, tags
            FROM radio_stations
            WHERE id = $id
            LIMIT 1;
            """;
        Add(cmd, "$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapRadioStation(reader) : null;
    }

    public void DeleteRadioStation(long id)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "DELETE FROM radio_stations WHERE id = $id;";
        Add(cmd, "$id", id);
        cmd.ExecuteNonQuery();
    }

    private static RadioStationRecord MapRadioStation(SqliteDataReader reader) =>
        new(
            reader.GetInt64(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.IsDBNull(6) ? null : reader.GetString(6),
            reader.IsDBNull(7) ? null : reader.GetString(7),
            reader.GetInt32(8),
            reader.IsDBNull(9) ? null : reader.GetString(9));

    // ------------------------------------------------------------------
    // Podcasts
    // ------------------------------------------------------------------

    public long SavePodcast(PodcastSearchResult podcast)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO podcasts (
                collection_id, name, author, feed_url, artwork_url, genre, created_at)
            VALUES (
                $collectionId, $name, $author, $feedUrl, $artworkUrl, $genre, $created)
            ON CONFLICT(collection_id) DO UPDATE SET
                name = excluded.name,
                author = excluded.author,
                feed_url = excluded.feed_url,
                artwork_url = excluded.artwork_url,
                genre = excluded.genre
            RETURNING id;
            """;
        Add(cmd, "$collectionId", podcast.CollectionId);
        Add(cmd, "$name", podcast.Name);
        Add(cmd, "$author", podcast.Author);
        Add(cmd, "$feedUrl", podcast.FeedUrl);
        Add(cmd, "$artworkUrl", podcast.ArtworkUrl);
        Add(cmd, "$genre", podcast.Genre);
        Add(cmd, "$created", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        return (long)cmd.ExecuteScalar()!;
    }

    public List<PodcastRecord> GetPodcasts()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, collection_id, name, author, feed_url, artwork_url, genre
            FROM podcasts
            ORDER BY name COLLATE NOCASE;
            """;
        using var reader = cmd.ExecuteReader();
        var result = new List<PodcastRecord>();
        while (reader.Read())
            result.Add(MapPodcast(reader));
        return result;
    }

    public PodcastRecord? GetPodcast(long id)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, collection_id, name, author, feed_url, artwork_url, genre
            FROM podcasts
            WHERE id = $id
            LIMIT 1;
            """;
        Add(cmd, "$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapPodcast(reader) : null;
    }

    public void DeletePodcast(long id)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "DELETE FROM podcasts WHERE id = $id;";
        Add(cmd, "$id", id);
        cmd.ExecuteNonQuery();
    }

    private static PodcastRecord MapPodcast(SqliteDataReader reader) =>
        new(
            reader.GetInt64(0),
            reader.GetInt64(1),
            reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.IsDBNull(6) ? null : reader.GetString(6));

    public Dictionary<string, PodcastEpisodeProgress> GetPodcastEpisodeProgress(long podcastId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT episode_key, position_seconds, duration_seconds, is_completed
            FROM podcast_episode_progress
            WHERE podcast_id = $podcastId;
            """;
        Add(cmd, "$podcastId", podcastId);
        using var reader = cmd.ExecuteReader();
        var result = new Dictionary<string, PodcastEpisodeProgress>(StringComparer.Ordinal);
        while (reader.Read())
        {
            var progress = new PodcastEpisodeProgress(
                reader.GetString(0),
                reader.GetDouble(1),
                reader.IsDBNull(2) ? null : reader.GetDouble(2),
                reader.GetInt32(3) != 0);
            result[progress.EpisodeKey] = progress;
        }
        return result;
    }

    public PodcastEpisodeProgress? GetPodcastEpisodeProgress(long podcastId, string episodeKey)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT episode_key, position_seconds, duration_seconds, is_completed
            FROM podcast_episode_progress
            WHERE podcast_id = $podcastId AND episode_key = $episodeKey
            LIMIT 1;
            """;
        Add(cmd, "$podcastId", podcastId);
        Add(cmd, "$episodeKey", episodeKey);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new PodcastEpisodeProgress(
                reader.GetString(0),
                reader.GetDouble(1),
                reader.IsDBNull(2) ? null : reader.GetDouble(2),
                reader.GetInt32(3) != 0)
            : null;
    }

    public void SavePodcastEpisodeProgress(
        long podcastId,
        string episodeKey,
        double positionSeconds,
        double? durationSeconds,
        bool isCompleted)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO podcast_episode_progress (
                podcast_id, episode_key, position_seconds, duration_seconds,
                is_completed, updated_at)
            VALUES (
                $podcastId, $episodeKey, $position, $duration,
                $completed, $updated)
            ON CONFLICT(podcast_id, episode_key) DO UPDATE SET
                position_seconds = excluded.position_seconds,
                duration_seconds = excluded.duration_seconds,
                is_completed = excluded.is_completed,
                updated_at = excluded.updated_at;
            """;
        Add(cmd, "$podcastId", podcastId);
        Add(cmd, "$episodeKey", episodeKey);
        Add(cmd, "$position", Math.Max(0, positionSeconds));
        Add(cmd, "$duration", durationSeconds);
        Add(cmd, "$completed", isCompleted ? 1 : 0);
        Add(cmd, "$updated", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------------------------
    // Playlisten – CRUD
    // ------------------------------------------------------------------

    /// <summary>Loads the persisted editable playback queue.</summary>
    /// <returns>The saved queue paths and current queue index.</returns>
    public PlaybackQueueSnapshot GetPlaybackQueue()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT position, path, is_current
            FROM playback_queue
            ORDER BY position;
            """;
        using var reader = cmd.ExecuteReader();
        var paths = new List<string>();
        var currentIndex = -1;
        while (reader.Read())
        {
            paths.Add(reader.GetString(1));
            if (reader.GetInt32(2) != 0)
                currentIndex = paths.Count - 1;
        }

        return new PlaybackQueueSnapshot(paths, currentIndex);
    }

    /// <summary>Replaces the persisted editable playback queue transactionally.</summary>
    /// <param name="paths">Queue paths in playback order.</param>
    /// <param name="currentIndex">Zero-based current queue index, or <c>-1</c> when no item is current.</param>
    public void SavePlaybackQueue(IReadOnlyList<string> paths, int currentIndex)
    {
        using var transaction = _conn.BeginTransaction();
        using (var deleteCommand = _conn.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM playback_queue;";
            deleteCommand.ExecuteNonQuery();
        }

        using var insertCommand = _conn.CreateCommand();
        insertCommand.Transaction = transaction;
        insertCommand.CommandText = """
            INSERT INTO playback_queue (position, path, is_current)
            VALUES ($position, $path, $current);
            """;
        var positionParameter = insertCommand.Parameters.Add("$position", SqliteType.Integer);
        var pathParameter = insertCommand.Parameters.Add("$path", SqliteType.Text);
        var currentParameter = insertCommand.Parameters.Add("$current", SqliteType.Integer);

        for (var index = 0; index < paths.Count; index++)
        {
            positionParameter.Value = index + 1;
            pathParameter.Value = paths[index];
            currentParameter.Value = index == currentIndex ? 1 : 0;
            insertCommand.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>
    /// Returns the paths of the previously playing queue, captured the last time the queue was
    /// replaced wholesale, so it can be restored on demand. Empty when no snapshot exists.
    /// </summary>
    /// <returns>The previous queue's ordered paths, or an empty list.</returns>
    public IReadOnlyList<string> GetPreviousPlaybackQueue()
    {
        var json = GetMeta("previous_playback_queue");
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    /// <summary>Stores the paths of the queue that was just replaced, for later restoration.</summary>
    /// <param name="paths">The previous queue's ordered paths.</param>
    public void SavePreviousPlaybackQueue(IReadOnlyList<string> paths)
    {
        SetMeta("previous_playback_queue", System.Text.Json.JsonSerializer.Serialize(paths));
    }

    public long CreateSmartPlaylist(string name, string filterCriteria)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO playlists (name, is_smart, filter_criteria, created_at, modified_at)
            VALUES ($name, 1, $filter, $now, $now)
            RETURNING id;
            """;
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$filter", filterCriteria);
        cmd.Parameters.AddWithValue("$now", now);
        return (long)cmd.ExecuteScalar()!;
    }

    public long CreatePlaylist(string name, string? description = null)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO playlists (name, description, created_at, modified_at)
            VALUES ($name, $desc, $now, $now)
            RETURNING id;
            """;
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$desc", (object?)description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$now", now);
        return (long)cmd.ExecuteScalar()!;
    }

    /// <summary>Creates a regular playlist and inserts all supplied paths transactionally.</summary>
    /// <param name="name">Playlist display name.</param>
    /// <param name="paths">Local paths or remote stream URLs in playlist order.</param>
    /// <returns>The new playlist identifier.</returns>
    public long CreatePlaylist(string name, IReadOnlyList<string> paths)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var transaction = _conn.BeginTransaction();
        using var playlistCommand = _conn.CreateCommand();
        playlistCommand.Transaction = transaction;
        playlistCommand.CommandText = """
            INSERT INTO playlists (name, created_at, modified_at)
            VALUES ($name, $now, $now)
            RETURNING id;
            """;
        playlistCommand.Parameters.AddWithValue("$name", name);
        playlistCommand.Parameters.AddWithValue("$now", now);
        var playlistId = (long)playlistCommand.ExecuteScalar()!;

        using var itemCommand = _conn.CreateCommand();
        itemCommand.Transaction = transaction;
        itemCommand.CommandText = """
            INSERT INTO playlist_tracks (
                playlist_id, track_id, path, position, added_at)
            VALUES (
                $playlistId,
                (SELECT id FROM tracks WHERE path = $path LIMIT 1),
                $path,
                $position,
                $now);
            """;
        var playlistParameter = itemCommand.Parameters.Add("$playlistId", Microsoft.Data.Sqlite.SqliteType.Integer);
        var pathParameter = itemCommand.Parameters.Add("$path", Microsoft.Data.Sqlite.SqliteType.Text);
        var positionParameter = itemCommand.Parameters.Add("$position", Microsoft.Data.Sqlite.SqliteType.Integer);
        var nowParameter = itemCommand.Parameters.Add("$now", Microsoft.Data.Sqlite.SqliteType.Integer);
        playlistParameter.Value = playlistId;
        nowParameter.Value = now;

        for (var index = 0; index < paths.Count; index++)
        {
            pathParameter.Value = paths[index];
            positionParameter.Value = index + 1;
            itemCommand.ExecuteNonQuery();
        }

        transaction.Commit();
        return playlistId;
    }

    public void UpdatePlaylist(long id, string name, string? description = null)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE playlists
            SET name = $name, description = $desc, modified_at = $now
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$desc", (object?)description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Updates the name and serialized criteria of an existing smart playlist.</summary>
    /// <param name="id">Smart-playlist database identifier.</param>
    /// <param name="name">Updated display name.</param>
    /// <param name="filterCriteria">Updated JSON-serialized smart-playlist criteria.</param>
    public void UpdateSmartPlaylist(long id, string name, string filterCriteria)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE playlists
            SET name = $name,
                filter_criteria = $filter,
                modified_at = $now
            WHERE id = $id
              AND is_smart = 1;
            """;
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$filter", filterCriteria);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void DeletePlaylist(long id)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "DELETE FROM playlists WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
        // ON DELETE CASCADE entfernt zugehörige playlist_tracks automatisch
    }

    public IEnumerable<PlaylistRecord> GetAllPlaylists()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT p.*, COUNT(pt.id) AS track_count
            FROM playlists p
            LEFT JOIN playlist_tracks pt ON pt.playlist_id = p.id
            GROUP BY p.id
            ORDER BY p.name COLLATE NOCASE;
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            yield return MapPlaylist(reader);
    }

    public PlaylistRecord? GetPlaylistById(long id)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT p.*, COUNT(pt.id) AS track_count
            FROM playlists p
            LEFT JOIN playlist_tracks pt ON pt.playlist_id = p.id
            WHERE p.id = $id
            GROUP BY p.id
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapPlaylist(reader) : null;
    }

    // ------------------------------------------------------------------
    // Playlist-Tracks – CRUD
    // ------------------------------------------------------------------

    public IEnumerable<PlaylistTrackRecord> GetPlaylistTracks(long playlistId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT * FROM playlist_tracks
            WHERE playlist_id = $pid
            ORDER BY position;
            """;
        cmd.Parameters.AddWithValue("$pid", playlistId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            yield return MapPlaylistTrack(reader);
    }

    public void AddTrackToPlaylist(long playlistId, string path, long? trackId = null)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO playlist_tracks (playlist_id, track_id, path, position, added_at)
            VALUES ($pid, $tid, $path,
                    COALESCE((SELECT MAX(position) FROM playlist_tracks WHERE playlist_id = $pid), 0) + 1,
                    $now);
            UPDATE playlists SET modified_at = $now WHERE id = $pid;
            """;
        cmd.Parameters.AddWithValue("$pid", playlistId);
        cmd.Parameters.AddWithValue("$tid", (object?)trackId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$path", path);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    public void RemoveTrackFromPlaylist(long playlistTrackId)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE playlists SET modified_at = $now
            WHERE id = (SELECT playlist_id FROM playlist_tracks WHERE id = $id);
            DELETE FROM playlist_tracks WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", playlistTrackId);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Verschiebt einen Track innerhalb der Playlist auf eine neue 1-basierte Position
    /// und nummeriert alle anderen Einträge lückenlos neu.
    /// </summary>
    public void MovePlaylistTrack(long playlistId, long playlistTrackId, int newPosition)
    {
        using var tx = _conn.BeginTransaction();
        try
        {
            using var selectCmd = _conn.CreateCommand();
            selectCmd.Transaction = tx;
            selectCmd.CommandText =
                "SELECT id FROM playlist_tracks WHERE playlist_id = $pid ORDER BY position;";
            selectCmd.Parameters.AddWithValue("$pid", playlistId);

            var ids = new List<long>();
            using (var reader = selectCmd.ExecuteReader())
                while (reader.Read())
                    ids.Add(reader.GetInt64(0));

            ids.Remove(playlistTrackId);
            ids.Insert(Math.Clamp(newPosition - 1, 0, ids.Count), playlistTrackId);

            for (int i = 0; i < ids.Count; i++)
            {
                using var updateCmd = _conn.CreateCommand();
                updateCmd.Transaction = tx;
                updateCmd.CommandText =
                    "UPDATE playlist_tracks SET position = $pos WHERE id = $id;";
                updateCmd.Parameters.AddWithValue("$pos", i + 1);
                updateCmd.Parameters.AddWithValue("$id", ids[i]);
                updateCmd.ExecuteNonQuery();
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            using var touchCmd = _conn.CreateCommand();
            touchCmd.Transaction = tx;
            touchCmd.CommandText =
                "UPDATE playlists SET modified_at = $now WHERE id = $pid;";
            touchCmd.Parameters.AddWithValue("$now", now);
            touchCmd.Parameters.AddWithValue("$pid", playlistId);
            touchCmd.ExecuteNonQuery();

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    // ------------------------------------------------------------------
    // Hilfsmethoden
    // ------------------------------------------------------------------

    private void Execute(string sql)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private int ExecuteInTransaction(
        SqliteTransaction tx,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var parameter in parameters)
            Add(cmd, parameter.Name, parameter.Value);
        return cmd.ExecuteNonQuery();
    }

    private object? ExecuteScalarInTransaction(
        SqliteTransaction tx,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var parameter in parameters)
            Add(cmd, parameter.Name, parameter.Value);
        return cmd.ExecuteScalar();
    }

    private void CreateAlbumsTable(SqliteTransaction tx)
    {
        ExecuteInTransaction(tx, """
            CREATE TABLE albums (
                id               INTEGER PRIMARY KEY AUTOINCREMENT,
                title            TEXT NOT NULL,
                source_directory TEXT NOT NULL DEFAULT '',
                artist_id        INTEGER REFERENCES artists(id),
                year             INTEGER,
                artwork_id       INTEGER REFERENCES artworks(id),
                is_favorite      INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX idx_albums_artist ON albums (artist_id);
            CREATE UNIQUE INDEX idx_albums_title_directory_identity
            ON albums (title COLLATE NOCASE, source_directory COLLATE NOCASE);
            """);
    }

    private static string NormalizeAlbumTitleKey(string? title) =>
        title?.Trim().ToUpperInvariant() ?? string.Empty;

    private string? GetMeta(string key)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM app_meta WHERE key = $key LIMIT 1;";
        Add(cmd, "$key", key);
        return cmd.ExecuteScalar() as string;
    }

    private void SetMeta(string key, string value)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO app_meta (key, value) VALUES ($key, $value)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """;
        Add(cmd, "$key", key);
        Add(cmd, "$value", value);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Returns portable history rows for background profile synchronization.</summary>
    public List<SyncedPlaybackHistoryEntry> GetHistoryForSync(int limit = 500)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, path, started_at, COALESCE(position_seconds, 0), duration_seconds,
                   media_type, title, subtitle, album, external_id, genre
            FROM play_history
            WHERE profile_id = $profile
            ORDER BY started_at DESC, id DESC LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 5000));
        using var reader = cmd.ExecuteReader();
        var result = new List<SyncedPlaybackHistoryEntry>();
        while (reader.Read())
        {
            var id = reader.GetInt64(0);
            var externalId = reader.IsDBNull(9) ? null : reader.GetString(9);
            result.Add(new SyncedPlaybackHistoryEntry(
                externalId ?? $"{Environment.MachineName}:{ActiveProfileId}:{id}",
                reader.GetString(1), reader.GetInt64(2), reader.GetDouble(3),
                reader.IsDBNull(4) ? null : reader.GetDouble(4), reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : reader.GetString(8),
                externalId,
                reader.IsDBNull(10) ? null : reader.GetString(10)));
        }
        return result;
    }

    /// <summary>Imports a remote history row once for the active profile.</summary>
    public void ImportSyncedHistory(SyncedPlaybackHistoryEntry entry)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            UPDATE play_history SET position_seconds = $position,
                duration_seconds = $duration,
                completed = CASE WHEN $duration IS NOT NULL AND $position >= $duration THEN 1 ELSE completed END
            WHERE profile_id = $profile AND external_id = $sync_id;
            INSERT INTO play_history(profile_id, path, started_at, duration_seconds,
                position_seconds, completed, media_type, title, subtitle, album,
                external_id, genre)
            SELECT $profile, $path, $started, $duration, $position,
                   CASE WHEN $duration IS NOT NULL AND $position >= $duration THEN 1 ELSE 0 END,
                   $media_type, $title, $subtitle, $album, $external_id, $genre
            WHERE NOT EXISTS (
                SELECT 1 FROM play_history WHERE profile_id = $profile AND external_id = $sync_id);
            """;
        Add(cmd, "$profile", ActiveProfileId); Add(cmd, "$path", entry.Path);
        Add(cmd, "$started", entry.StartedAtUnix); Add(cmd, "$duration", entry.DurationSeconds);
        Add(cmd, "$position", entry.PositionSeconds); Add(cmd, "$media_type", entry.MediaType);
        Add(cmd, "$title", entry.Title); Add(cmd, "$subtitle", entry.Subtitle);
        Add(cmd, "$album", entry.Album); Add(cmd, "$external_id", entry.SyncId);
        Add(cmd, "$genre", entry.Genre); Add(cmd, "$sync_id", entry.SyncId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Invalidates empty rating timestamps produced by the short-lived batched
    /// search implementation, whose search responses did not reliably include
    /// community ratings. Direct recording lookups will repopulate them once.
    /// </summary>
    private void RepairUnreliableBatchedMusicBrainzRatingCache()
    {
        const string marker = "musicbrainz_rating_direct_lookup_v1";
        if (GetMeta(marker) is not null)
            return;
        Execute("""
            UPDATE tracks
            SET musicbrainz_rating_fetched_at = NULL
            WHERE musicbrainz_track_id IS NOT NULL
              AND musicbrainz_rating IS NULL
              AND musicbrainz_rating_fetched_at IS NOT NULL;
            """);
        SetMeta(marker, "1");
    }

    /// <summary>
    /// Makes previously rated recordings eligible for one enrichment refresh
    /// after supplemental MusicBrainz genres and tags are introduced.
    /// </summary>
    private void InvalidateRatingsMissingMusicBrainzGenres()
    {
        const string marker = "musicbrainz_genre_enrichment_v1";
        if (GetMeta(marker) is not null)
            return;
        Execute("""
            UPDATE tracks
            SET musicbrainz_rating_fetched_at = NULL
            WHERE musicbrainz_track_id IS NOT NULL
              AND musicbrainz_genres IS NULL
              AND musicbrainz_tags IS NULL;
            """);
        SetMeta(marker, "1");
    }

    private void SetFavorite(string table, long id, bool value)
    {
        if (string.Equals(table, "tracks", StringComparison.Ordinal))
        {
            using var profile = _conn.CreateCommand();
            profile.CommandText = """
                INSERT INTO profile_track_state(profile_id, track_id, is_favorite)
                VALUES ($profile, $id, $value)
                ON CONFLICT(profile_id, track_id) DO UPDATE SET is_favorite = excluded.is_favorite;
                """;
            Add(profile, "$profile", ActiveProfileId);
            Add(profile, "$id", id);
            Add(profile, "$value", value ? 1 : 0);
            profile.ExecuteNonQuery();
        }
        else if (string.Equals(table, "artists", StringComparison.Ordinal) ||
                 string.Equals(table, "albums", StringComparison.Ordinal))
        {
            var stateTable = table == "artists" ? "profile_artist_state" : "profile_album_state";
            var idColumn = table == "artists" ? "artist_id" : "album_id";
            using var profile = _conn.CreateCommand();
            profile.CommandText = $"""
                INSERT INTO {stateTable}(profile_id, {idColumn}, is_favorite)
                VALUES ($profile, $id, $value)
                ON CONFLICT(profile_id, {idColumn}) DO UPDATE SET is_favorite = excluded.is_favorite;
                """;
            Add(profile, "$profile", ActiveProfileId);
            Add(profile, "$id", id);
            Add(profile, "$value", value ? 1 : 0);
            profile.ExecuteNonQuery();
        }
        // Keep the legacy columns in sync only for the default profile.  Other
        // profiles are represented exclusively by the profile state tables so
        // changing a favorite cannot leak into another user's view.
        if (string.Equals(ActiveProfileId, "standard", StringComparison.Ordinal))
        {
            using var cmd = _conn.CreateCommand();
            cmd.CommandText = $"UPDATE {table} SET is_favorite = $value WHERE id = $id;";
            Add(cmd, "$value", value ? 1 : 0);
            Add(cmd, "$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    private void MigrateArtworkFiles()
    {
        using var select = _conn.CreateCommand();
        select.CommandText = """
            SELECT id, content_hash, mime_type, data
            FROM artworks
            WHERE data IS NOT NULL
              AND (original_path IS NULL OR thumb_96_path IS NULL OR thumb_320_path IS NULL);
            """;
        using var reader = select.ExecuteReader();
        var rows = new List<(long Id, string Hash, string? Mime, byte[] Data)>();
        while (reader.Read())
            rows.Add((reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), (byte[])reader.GetValue(3)));
        reader.Close();

        foreach (var row in rows)
        {
            var files = ArtworkCache.EnsureFiles(row.Hash, row.Data, row.Mime);
            using var update = _conn.CreateCommand();
            update.CommandText = """
                UPDATE artworks
                SET original_path = $original,
                    thumb_96_path = $thumb96,
                    thumb_320_path = $thumb320
                WHERE id = $id;
                """;
            Add(update, "$original", files.OriginalPath);
            Add(update, "$thumb96", files.Thumb96Path);
            Add(update, "$thumb320", files.Thumb320Path);
            Add(update, "$id", row.Id);
            update.ExecuteNonQuery();
        }
    }

    private void RepairArtworkFilesForCurrentRoot()
    {
        using var select = _conn.CreateCommand();
        select.CommandText = """
            SELECT id, content_hash, mime_type, data, original_path, thumb_96_path, thumb_320_path
            FROM artworks
            WHERE data IS NOT NULL;
            """;
        using var reader = select.ExecuteReader();
        var rows = new List<(long Id, string Hash, string? Mime, byte[] Data, string? Original, string? Thumb96, string? Thumb320)>();
        while (reader.Read())
        {
            rows.Add((
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                (byte[])reader.GetValue(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6)));
        }
        reader.Close();

        foreach (var row in rows)
        {
            if (File.Exists(row.Original) && File.Exists(row.Thumb96) && File.Exists(row.Thumb320))
                continue;

            var files = ArtworkCache.EnsureFiles(row.Hash, row.Data, row.Mime);
            using var update = _conn.CreateCommand();
            update.CommandText = """
                UPDATE artworks
                SET original_path = $original,
                    thumb_96_path = $thumb96,
                    thumb_320_path = $thumb320
                WHERE id = $id;
                """;
            Add(update, "$original", files.OriginalPath);
            Add(update, "$thumb96", files.Thumb96Path);
            Add(update, "$thumb320", files.Thumb320Path);
            Add(update, "$id", row.Id);
            update.ExecuteNonQuery();
        }
    }

    private void EnsureColumn(string table, string column, string definition)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table});";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                return;
        Execute($"ALTER TABLE {table} ADD COLUMN {column} {definition};");
    }

    private void TrimExistingTrackTitles()
    {
        var titles = new List<(long Id, string? Title, string? SortTitle)>();
        using (var select = _conn.CreateCommand())
        {
            select.CommandText = "SELECT id, title, sort_title FROM tracks;";
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                titles.Add((
                    reader.GetInt64(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2)));
            }
        }

        using var tx = _conn.BeginTransaction();
        foreach (var track in titles)
        {
            var title = TrimToNull(track.Title);
            var sortTitle = TrimToNull(track.SortTitle);
            if (string.Equals(title, track.Title, StringComparison.Ordinal) &&
                string.Equals(sortTitle, track.SortTitle, StringComparison.Ordinal))
            {
                continue;
            }

            using var update = _conn.CreateCommand();
            update.Transaction = tx;
            update.CommandText = """
                UPDATE tracks
                SET title = $title,
                    sort_title = $sort_title
                WHERE id = $id;
                """;
            Add(update, "$title", (object?)title ?? DBNull.Value);
            Add(update, "$sort_title", (object?)sortTitle ?? DBNull.Value);
            Add(update, "$id", track.Id);
            update.ExecuteNonQuery();
        }
        tx.Commit();
    }

    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void MigrateNormalizedLibrary()
    {
        using var tx = _conn.BeginTransaction();
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT id, artist, album_artist, album, year, cover_data, cover_mime_type,
                   COALESCE(source_path, path)
            FROM tracks
            WHERE artist_id IS NULL OR album_id IS NULL OR cover_data IS NOT NULL;
            """;
        using var reader = cmd.ExecuteReader();
        var rows = new List<(
            long Id,
            string? Artist,
            string? AlbumArtist,
            string? Album,
            int? Year,
            byte[]? Cover,
            string? Mime,
            string SourcePath)>();
        while (reader.Read())
            rows.Add((
                reader.GetInt64(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.IsDBNull(5) ? null : (byte[])reader.GetValue(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.GetString(7)));
        reader.Close();

        foreach (var row in rows)
        {
            var artistId  = EnsureArtist(row.Artist, tx);
            var artworkId = EnsureArtwork(row.Cover, row.Mime, tx);
            var albumId = EnsureAlbum(
                row.Album,
                row.AlbumArtist ?? row.Artist,
                row.Year,
                artworkId,
                GetPhysicalAlbumDirectory(row.SourcePath),
                tx);
            using var update = _conn.CreateCommand();
            update.Transaction = tx;
            update.CommandText = """
                UPDATE tracks
                SET artist_id = $artist_id,
                    album_id = $album_id,
                    cover_data = NULL
                WHERE id = $id;
                """;
            Add(update, "$artist_id", artistId);
            Add(update, "$album_id", albumId);
            Add(update, "$id", row.Id);
            update.ExecuteNonQuery();
        }

        tx.Commit();
    }

    private long? EnsureArtist(string? name, SqliteTransaction tx) =>
        EnsureArtist(name, null, tx);

    private long? EnsureArtist(string? name, string? musicBrainzArtistId, SqliteTransaction tx)
    {
        var normalized = ArtistNameNormalizer.NormalizeDisplayName(name);
        var key = ArtistNameNormalizer.CreateComparisonKey(normalized);
        var normalizedMusicBrainzId = NormalizeMusicBrainzArtistId(musicBrainzArtistId);
        EnsureArtistComparisonCache(tx);
        if (normalizedMusicBrainzId is not null)
        {
            using var musicBrainzLookup = _conn.CreateCommand();
            musicBrainzLookup.Transaction = tx;
            musicBrainzLookup.CommandText = """
                SELECT id, name
                FROM artists
                WHERE musicbrainz_artist_id = $musicbrainz_artist_id COLLATE NOCASE
                ORDER BY id
                LIMIT 1;
                """;
            Add(musicBrainzLookup, "$musicbrainz_artist_id", normalizedMusicBrainzId);
            using var reader = musicBrainzLookup.ExecuteReader();
            if (reader.Read())
            {
                var matchedId = reader.GetInt64(0);
                var matchedName = reader.GetString(1);
                _artistsByComparisonKey![key] = (matchedId, matchedName);
                _artistNamesById![matchedId] = matchedName;
                return matchedId;
            }
        }

        if (_artistsByComparisonKey!.TryGetValue(key, out var existing))
        {
            if (normalizedMusicBrainzId is not null)
            {
                using var update = _conn.CreateCommand();
                update.Transaction = tx;
                update.CommandText = """
                    UPDATE artists
                    SET musicbrainz_artist_id = COALESCE(musicbrainz_artist_id, $musicbrainz_artist_id)
                    WHERE id = $id;
                    """;
                Add(update, "$musicbrainz_artist_id", normalizedMusicBrainzId);
                Add(update, "$id", existing.Id);
                update.ExecuteNonQuery();
            }
            return existing.Id;
        }

        using var cmd = _conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO artists (name, musicbrainz_artist_id) VALUES ($name, $musicbrainz_artist_id)
            ON CONFLICT(name) DO NOTHING;
            SELECT id FROM artists WHERE name = $name COLLATE NOCASE LIMIT 1;
            """;
        Add(cmd, "$name", normalized);
        Add(cmd, "$musicbrainz_artist_id", normalizedMusicBrainzId);
        var id = Convert.ToInt64(cmd.ExecuteScalar());
        _artistsByComparisonKey[key] = (id, normalized);
        _artistNamesById![id] = normalized;
        return id;
    }

    private static string? NormalizeMusicBrainzArtistId(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();

    private string GetCanonicalArtistName(long? artistId, string? fallback)
    {
        if (artistId is long id &&
            _artistNamesById is not null &&
            _artistNamesById.TryGetValue(id, out var name))
        {
            return name;
        }

        return ArtistNameNormalizer.NormalizeDisplayName(fallback);
    }

    private void EnsureArtistComparisonCache(SqliteTransaction tx)
    {
        if (_artistsByComparisonKey is not null)
            return;

        _artistsByComparisonKey = new Dictionary<string, (long Id, string Name)>(StringComparer.Ordinal);
        _artistNamesById = new Dictionary<long, string>();
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT id, name FROM artists ORDER BY id;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var id = reader.GetInt64(0);
            var name = reader.GetString(1);
            _artistNamesById[id] = name;
            _artistsByComparisonKey.TryAdd(
                ArtistNameNormalizer.CreateComparisonKey(name),
                (id, name));
        }
        reader.Close();

        cmd.CommandText = """
            SELECT aa.alias_key, ar.id, ar.name
            FROM artist_aliases aa
            JOIN artists ar ON ar.id = aa.artist_id;
            """;
        using var aliasReader = cmd.ExecuteReader();
        while (aliasReader.Read())
        {
            var key = aliasReader.GetString(0);
            var id = aliasReader.GetInt64(1);
            var name = aliasReader.GetString(2);
            _artistsByComparisonKey[key] = (id, name);
        }
    }

    private void ClearArtistIdentityCache()
    {
        _artistsByComparisonKey = null;
        _artistNamesById = null;
    }

    private long? EnsureArtwork(byte[]? data, string? mimeType, SqliteTransaction tx)
    {
        if (data is null || data.Length == 0)
            return null;
        var hash = Convert.ToHexString(SHA256.HashData(data));
        var files = ArtworkCache.EnsureFiles(hash, data, mimeType);
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO artworks (content_hash, mime_type, data, original_path, thumb_96_path, thumb_320_path)
            VALUES ($hash, $mime, $data, $original, $thumb96, $thumb320)
            ON CONFLICT(content_hash) DO UPDATE SET
                original_path = COALESCE(artworks.original_path, excluded.original_path),
                thumb_96_path = COALESCE(artworks.thumb_96_path, excluded.thumb_96_path),
                thumb_320_path = COALESCE(artworks.thumb_320_path, excluded.thumb_320_path);
            SELECT id FROM artworks WHERE content_hash = $hash LIMIT 1;
            """;
        Add(cmd, "$hash", hash);
        Add(cmd, "$mime", mimeType);
        Add(cmd, "$data", data);
        Add(cmd, "$original", files.OriginalPath);
        Add(cmd, "$thumb96", files.Thumb96Path);
        Add(cmd, "$thumb320", files.Thumb320Path);
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private long? EnsureAlbum(
        string? title,
        string? displayArtist,
        int? year,
        long? artworkId,
        string sourceDirectory,
        SqliteTransaction tx)
    {
        var normalizedTitle = string.IsNullOrWhiteSpace(title) ? "" : title.Trim();
        var normalizedYear  = year ?? 0;
        var albumArtistId = EnsureArtist(GetFirstArtist(displayArtist), tx);
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE albums
            SET artwork_id = COALESCE(artwork_id, $artwork_id),
                artist_id = CASE
                    WHEN artist_id IS NULL OR artist_id = $artist_id THEN artist_id
                    ELSE NULL
                END
            WHERE id = (
                SELECT id
                FROM albums
                WHERE title = $title COLLATE NOCASE
                  AND source_directory = $source_directory COLLATE NOCASE
                ORDER BY id
                LIMIT 1
            );

            INSERT INTO albums (title, source_directory, artist_id, year, artwork_id)
            SELECT $title, $source_directory, $artist_id, $year, $artwork_id
            WHERE NOT EXISTS (
                SELECT 1
                FROM albums
                WHERE title = $title COLLATE NOCASE
                  AND source_directory = $source_directory COLLATE NOCASE
            );

            SELECT id FROM albums
            WHERE title = $title COLLATE NOCASE
              AND source_directory = $source_directory COLLATE NOCASE
            ORDER BY id
            LIMIT 1;
            """;
        Add(cmd, "$title", normalizedTitle);
        Add(cmd, "$source_directory", sourceDirectory);
        Add(cmd, "$artist_id", albumArtistId);
        Add(cmd, "$year", normalizedYear);
        Add(cmd, "$artwork_id", artworkId);
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private AlbumPresentationState? GetTrackAlbumPresentationState(
        string trackPath,
        SqliteTransaction transaction)
    {
        using var command = _conn.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT al.id, al.source_directory, al.artwork_id, COALESCE(al.is_favorite, 0)
            FROM tracks t
            JOIN albums al ON al.id = t.album_id
            WHERE t.path = $path
            LIMIT 1;
            """;
        Add(command, "$path", trackPath);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new AlbumPresentationState(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetInt64(2),
                reader.GetInt32(3) != 0)
            : null;
    }

    private void PreserveAlbumPresentationState(
        long? targetAlbumId,
        string targetSourceDirectory,
        AlbumPresentationState? previousState,
        SqliteTransaction transaction)
    {
        if (targetAlbumId is not long albumId ||
            previousState is not { } state ||
            state.AlbumId == albumId ||
            !string.Equals(state.SourceDirectory, targetSourceDirectory, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using var command = _conn.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE albums
            SET artwork_id = COALESCE(artwork_id, $artwork_id),
                is_favorite = MAX(is_favorite, $is_favorite)
            WHERE id = $album_id;
            """;
        Add(command, "$artwork_id", state.ArtworkId);
        Add(command, "$is_favorite", state.IsFavorite ? 1 : 0);
        Add(command, "$album_id", albumId);
        command.ExecuteNonQuery();
    }

    private sealed record AlbumPresentationState(
        long AlbumId,
        string SourceDirectory,
        long? ArtworkId,
        bool IsFavorite);

    private static string GetPhysicalAlbumDirectory(string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
            return string.Empty;

        var directory = Path.GetDirectoryName(sourcePath) ?? string.Empty;
        var leaf = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
        if (!DiscDirectoryNameRegex.IsMatch(leaf))
            return directory;

        return Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(directory))
               ?? directory;
    }

    private static string MakeAlbumDirectoryKey(string? title, string? sourceDirectory) =>
        $"{NormalizeAlbumTitleKey(title)}\u001f{sourceDirectory?.Trim().ToUpperInvariant() ?? string.Empty}";

    private static readonly Regex DiscDirectoryNameRegex = new(
        @"^(?:cd|disc|disk|dvd)[\s._-]*0*[1-9]\d?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string? GetFirstArtist(string? displayArtist)
    {
        if (string.IsNullOrWhiteSpace(displayArtist))
            return displayArtist;

        return displayArtist
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? displayArtist.Trim();
    }

    private static void BindTrack(SqliteCommand cmd, TrackRecord t)
    {
        Add(cmd, "$path",                   t.Path);
        Add(cmd, "$source_path",            string.IsNullOrWhiteSpace(t.SourcePath) ? t.Path : t.SourcePath);
        Add(cmd, "$cue_path",               (object?)t.CuePath ?? DBNull.Value);
        Add(cmd, "$segment_start",          (object?)t.SegmentStart ?? DBNull.Value);
        Add(cmd, "$segment_end",            (object?)t.SegmentEnd ?? DBNull.Value);
        Add(cmd, "$file_name",              t.FileName);
        Add(cmd, "$file_size",              (object?)t.FileSize ?? DBNull.Value);
        Add(cmd, "$modified_at",            t.ModifiedAt);
        Add(cmd, "$added_at",               t.AddedAt);
        Add(cmd, "$format",                 (object?)t.Format ?? DBNull.Value);
        Add(cmd, "$duration",               (object?)t.Duration ?? DBNull.Value);
        Add(cmd, "$sample_rate",            (object?)t.SampleRate ?? DBNull.Value);
        Add(cmd, "$bit_depth",              (object?)t.BitDepth ?? DBNull.Value);
        Add(cmd, "$channels",               (object?)t.Channels ?? DBNull.Value);
        Add(cmd, "$bitrate",                (object?)t.Bitrate ?? DBNull.Value);
        Add(cmd, "$is_lossless",            t.IsLossless ? 1 : 0);
        Add(cmd, "$is_dsd",                 t.IsDsd ? 1 : 0);
        Add(cmd, "$dsd_rate",               (object?)t.DsdRate ?? DBNull.Value);
        Add(cmd, "$title",                  (object?)t.Title ?? DBNull.Value);
        Add(cmd, "$sort_title",             (object?)t.SortTitle ?? DBNull.Value);
        Add(cmd, "$artist",                 (object?)t.Artist ?? DBNull.Value);
        Add(cmd, "$sort_artist",            (object?)t.SortArtist ?? DBNull.Value);
        Add(cmd, "$album_artist",           (object?)t.AlbumArtist ?? DBNull.Value);
        Add(cmd, "$sort_album_artist",      (object?)t.SortAlbumArtist ?? DBNull.Value);
        Add(cmd, "$album",                  (object?)t.Album ?? DBNull.Value);
        Add(cmd, "$sort_album",             (object?)t.SortAlbum ?? DBNull.Value);
        Add(cmd, "$genre",                  (object?)t.Genre ?? DBNull.Value);
        Add(cmd, "$year",                   (object?)t.Year ?? DBNull.Value);
        Add(cmd, "$date",                   (object?)t.Date ?? DBNull.Value);
        Add(cmd, "$track_number",           (object?)t.TrackNumber ?? DBNull.Value);
        Add(cmd, "$track_total",            (object?)t.TrackTotal ?? DBNull.Value);
        Add(cmd, "$disc_number",            (object?)t.DiscNumber ?? DBNull.Value);
        Add(cmd, "$disc_total",             (object?)t.DiscTotal ?? DBNull.Value);
        Add(cmd, "$composer",               (object?)t.Composer ?? DBNull.Value);
        Add(cmd, "$conductor",              (object?)t.Conductor ?? DBNull.Value);
        Add(cmd, "$lyricist",               (object?)t.Lyricist ?? DBNull.Value);
        Add(cmd, "$lyrics",                 (object?)t.Lyrics ?? DBNull.Value);
        Add(cmd, "$comment",                (object?)t.Comment ?? DBNull.Value);
        Add(cmd, "$copyright",              (object?)t.Copyright ?? DBNull.Value);
        Add(cmd, "$publisher",              (object?)t.Publisher ?? DBNull.Value);
        Add(cmd, "$encoded_by",             (object?)t.EncodedBy ?? DBNull.Value);
        Add(cmd, "$encoding_settings",      (object?)t.EncodingSettings ?? DBNull.Value);
        Add(cmd, "$bpm",                    (object?)t.Bpm ?? DBNull.Value);
        Add(cmd, "$compilation",            t.Compilation ? 1 : 0);
        Add(cmd, "$isrc",                   (object?)t.Isrc ?? DBNull.Value);
        Add(cmd, "$language",               (object?)t.Language ?? DBNull.Value);
        Add(cmd, "$mood",                   (object?)t.Mood ?? DBNull.Value);
        Add(cmd, "$replay_gain_track",      (object?)t.ReplayGainTrack ?? DBNull.Value);
        Add(cmd, "$replay_gain_album",      (object?)t.ReplayGainAlbum ?? DBNull.Value);
        Add(cmd, "$musicbrainz_track_id",   (object?)t.MusicBrainzTrackId ?? DBNull.Value);
        Add(cmd, "$musicbrainz_release_id", (object?)t.MusicBrainzReleaseId ?? DBNull.Value);
        Add(cmd, "$musicbrainz_artist_id",  (object?)t.MusicBrainzArtistId ?? DBNull.Value);
        Add(cmd, "$acoustid_fingerprint",   (object?)t.AcoustIdFingerprint ?? DBNull.Value);
        Add(cmd, "$album_artist_inferred",  t.AlbumArtistInferred ? 1 : 0);
        Add(cmd, "$has_cover",              t.HasCover ? 1 : 0);
        Add(cmd, "$cover_mime_type",        (object?)t.CoverMimeType ?? DBNull.Value);
        // Artwork wird dedupliziert in `artworks` gespeichert; in `tracks` bleibt kein Duplikat.
        Add(cmd, "$cover_data",             DBNull.Value);
    }

    private static TrackRecord MapRow(SqliteDataReader r)
    {
        return new TrackRecord
        {
            Id                    = r.GetInt64(r.GetOrdinal("id")),
            Path                  = r.GetString(r.GetOrdinal("path")),
            SourcePath            = NullableString(r, "source_path") ?? r.GetString(r.GetOrdinal("path")),
            CuePath               = NullableString(r, "cue_path"),
            SegmentStart          = NullableDouble(r, "segment_start"),
            SegmentEnd            = NullableDouble(r, "segment_end"),
            FileName              = r.GetString(r.GetOrdinal("file_name")),
            FileSize              = NullableLong(r, "file_size"),
            ModifiedAt            = r.GetInt64(r.GetOrdinal("modified_at")),
            AddedAt               = r.GetInt64(r.GetOrdinal("added_at")),
            Format                = NullableString(r, "format"),
            Duration              = NullableDouble(r, "duration"),
            SampleRate            = NullableInt(r, "sample_rate"),
            BitDepth              = NullableInt(r, "bit_depth"),
            Channels              = NullableInt(r, "channels"),
            Bitrate               = NullableInt(r, "bitrate"),
            IsLossless            = r.GetInt32(r.GetOrdinal("is_lossless")) != 0,
            IsDsd                 = r.GetInt32(r.GetOrdinal("is_dsd")) != 0,
            DsdRate               = NullableInt(r, "dsd_rate"),
            Title                 = NullableString(r, "title"),
            SortTitle             = NullableString(r, "sort_title"),
            Artist                = NullableString(r, "artist"),
            SortArtist            = NullableString(r, "sort_artist"),
            AlbumArtist           = NullableString(r, "album_artist"),
            SortAlbumArtist       = NullableString(r, "sort_album_artist"),
            Album                 = NullableString(r, "album"),
            SortAlbum             = NullableString(r, "sort_album"),
            Genre                 = NullableString(r, "genre"),
            Year                  = NullableInt(r, "year"),
            Date                  = NullableString(r, "date"),
            TrackNumber           = NullableInt(r, "track_number"),
            TrackTotal            = NullableInt(r, "track_total"),
            DiscNumber            = NullableInt(r, "disc_number"),
            DiscTotal             = NullableInt(r, "disc_total"),
            Composer              = NullableString(r, "composer"),
            Conductor             = NullableString(r, "conductor"),
            Lyricist              = NullableString(r, "lyricist"),
            Lyrics                = NullableString(r, "lyrics"),
            DownloadedLyrics      = NullableString(r, "downloaded_lyrics"),
            SyncedLyrics          = NullableString(r, "synced_lyrics"),
            LyricsSource          = NullableString(r, "lyrics_source"),
            LyricsFetchedAt       = NullableLong(r, "lyrics_fetched_at"),
            Comment               = NullableString(r, "comment"),
            Copyright             = NullableString(r, "copyright"),
            Publisher             = NullableString(r, "publisher"),
            EncodedBy             = NullableString(r, "encoded_by"),
            EncodingSettings      = NullableString(r, "encoding_settings"),
            Bpm                   = NullableInt(r, "bpm"),
            Compilation           = r.GetInt32(r.GetOrdinal("compilation")) != 0,
            AlbumArtistInferred   = r.GetInt32(r.GetOrdinal("album_artist_inferred")) != 0,
            Isrc                  = NullableString(r, "isrc"),
            Language              = NullableString(r, "language"),
            Mood                  = NullableString(r, "mood"),
            ReplayGainTrack       = NullableString(r, "replay_gain_track"),
            ReplayGainAlbum       = NullableString(r, "replay_gain_album"),
            MusicBrainzTrackId    = NullableString(r, "musicbrainz_track_id"),
            UserRating            = NullableInt(r, "user_rating") ?? 0,
            MusicBrainzRating     = NullableDouble(r, "musicbrainz_rating"),
            MusicBrainzRatingVotes = NullableInt(r, "musicbrainz_rating_votes"),
            MusicBrainzRatingFetchedAt = NullableLong(r, "musicbrainz_rating_fetched_at"),
            MusicBrainzGenres      = NullableString(r, "musicbrainz_genres"),
            MusicBrainzTags        = NullableString(r, "musicbrainz_tags"),
            MusicBrainzReleaseId  = NullableString(r, "musicbrainz_release_id"),
            MusicBrainzArtistId   = NullableString(r, "musicbrainz_artist_id"),
            AcoustIdFingerprint   = NullableString(r, "acoustid_fingerprint"),
            HasCover              = r.GetInt32(r.GetOrdinal("has_cover")) != 0,
            CoverMimeType         = NullableString(r, "cover_mime_type"),
            CoverData             = r.IsDBNull(r.GetOrdinal("cover_data"))
                                        ? null
                                        : (byte[])r.GetValue(r.GetOrdinal("cover_data")),
        };
    }

    private static ArtistInfo MapArtistInfo(SqliteDataReader reader) => new(
        reader.GetInt64(0),
        reader.GetString(1),
        reader.GetInt32(2) != 0,
        reader.IsDBNull(3) ? null : reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetString(4),
        reader.IsDBNull(5) ? null : reader.GetString(5),
        reader.IsDBNull(6) ? null : reader.GetString(6),
        reader.IsDBNull(7) ? null : reader.GetInt64(7),
        reader.GetInt32(8) != 0)
    {
        MusicBrainzArtistId = NullableStringIfPresent(reader, "musicbrainz_artist_id")
    };

    private static void Add(SqliteCommand cmd, string name, object? value)
        => cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);

    private static string? NullableString(SqliteDataReader r, string col)
    {
        int ord = r.GetOrdinal(col);
        return r.IsDBNull(ord) ? null : r.GetString(ord);
    }

    private static string? NullableStringIfPresent(SqliteDataReader reader, string columnName)
    {
        for (var index = 0; index < reader.FieldCount; index++)
        {
            if (string.Equals(reader.GetName(index), columnName, StringComparison.OrdinalIgnoreCase))
                return reader.IsDBNull(index) ? null : reader.GetString(index);
        }
        return null;
    }

    private static int? NullableInt(SqliteDataReader r, string col)
    {
        int ord = r.GetOrdinal(col);
        return r.IsDBNull(ord) ? null : r.GetInt32(ord);
    }

    private static long? NullableLong(SqliteDataReader r, string col)
    {
        int ord = r.GetOrdinal(col);
        return r.IsDBNull(ord) ? null : r.GetInt64(ord);
    }

    private static double? NullableDouble(SqliteDataReader r, string col)
    {
        int ord = r.GetOrdinal(col);
        return r.IsDBNull(ord) ? null : r.GetDouble(ord);
    }

    private static PlaylistRecord MapPlaylist(SqliteDataReader r) => new()
    {
        Id              = r.GetInt64(r.GetOrdinal("id")),
        Name            = r.GetString(r.GetOrdinal("name")),
        Description     = NullableString(r, "description"),
        TrackCount      = r.GetInt32(r.GetOrdinal("track_count")),
        CreatedAt       = r.GetInt64(r.GetOrdinal("created_at")),
        ModifiedAt      = r.GetInt64(r.GetOrdinal("modified_at")),
        IsSmartPlaylist = r.GetInt32(r.GetOrdinal("is_smart")) != 0,
        FilterCriteria  = NullableString(r, "filter_criteria"),
    };

    private static PlaylistTrackRecord MapPlaylistTrack(SqliteDataReader r) => new()
    {
        Id         = r.GetInt64(r.GetOrdinal("id")),
        PlaylistId = r.GetInt64(r.GetOrdinal("playlist_id")),
        TrackId    = NullableLong(r, "track_id"),
        Path       = r.GetString(r.GetOrdinal("path")),
        Position   = r.GetInt32(r.GetOrdinal("position")),
        AddedAt    = r.GetInt64(r.GetOrdinal("added_at")),
    };

    // ------------------------------------------------------------------
    // Dashboard-Abfragen
    // ------------------------------------------------------------------

    /// <summary>Returns the four dashboard counters without materialising library rows.</summary>
    public DashboardLibrarySummary GetDashboardLibrarySummary()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT (SELECT COUNT(*) FROM albums a
                    WHERE EXISTS (SELECT 1 FROM tracks t WHERE t.album_id = a.id)),
                   (SELECT COUNT(*) FROM tracks),
                   (SELECT COUNT(*) FROM artists ar
                    WHERE EXISTS (
                        SELECT 1 FROM albums a
                        JOIN tracks t ON t.album_id = a.id
                        WHERE a.artist_id = ar.id
                    )),
                   (SELECT COUNT(*) FROM tracks WHERE is_favorite != 0);
            """;
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new DashboardLibrarySummary(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3))
            : new DashboardLibrarySummary(0, 0, 0, 0);
    }

    /// <summary>Returns total listened seconds, optionally limited to history since a Unix timestamp.</summary>
    public double GetTotalListeningSeconds(long? sinceUnix = null, long? untilUnix = null)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT COALESCE(SUM(position_seconds), 0)
            FROM play_history
            WHERE profile_id = $profile AND position_seconds > 0
              AND ($since IS NULL OR started_at >= $since)
              AND ($until IS NULL OR started_at < $until);
            """;
        cmd.Parameters.AddWithValue("$since", (object?)sinceUnix ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$until", (object?)untilUnix ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        return Convert.ToDouble(cmd.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture);
    }

    /// <summary>Returns listened seconds split into equally sized chronological buckets.</summary>
    /// <param name="sinceUnix">Optional inclusive lower Unix-time bound; all history is used when omitted.</param>
    /// <param name="bucketCount">Requested number of chronological buckets, clamped to 2–366.</param>
    /// <returns>One listened-seconds total for each chronological bucket.</returns>
    public IReadOnlyList<double> GetListeningTrend(long? sinceUnix = null, int bucketCount = 5)
    {
        bucketCount = Math.Clamp(bucketCount, 2, 366);
        var end = DateTimeOffset.Now.ToUnixTimeSeconds() + 1;
        long start;
        using (var startCmd = _conn.CreateCommand())
        {
            startCmd.CommandText = "SELECT COALESCE($since, MIN(started_at), $end) FROM play_history WHERE profile_id = $profile;";
            startCmd.Parameters.AddWithValue("$since", (object?)sinceUnix ?? DBNull.Value);
            startCmd.Parameters.AddWithValue("$end", end);
            startCmd.Parameters.AddWithValue("$profile", ActiveProfileId);
            start = Convert.ToInt64(startCmd.ExecuteScalar() ?? end, CultureInfo.InvariantCulture);
        }

        var width = Math.Max(1d, (end - start) / (double)bucketCount);
        var result = new double[bucketCount];
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT MIN($last, CAST((started_at - $start) / $width AS INTEGER)) AS bucket,
                   SUM(position_seconds)
            FROM play_history
            WHERE profile_id = $profile AND position_seconds > 0 AND started_at >= $start AND started_at < $end
            GROUP BY bucket;
            """;
        cmd.Parameters.AddWithValue("$last", bucketCount - 1);
        cmd.Parameters.AddWithValue("$start", start);
        cmd.Parameters.AddWithValue("$end", end);
        cmd.Parameters.AddWithValue("$width", width);
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var index = reader.GetInt32(0);
            if (index >= 0 && index < result.Length)
                result[index] = reader.GetDouble(1);
        }
        return result;
    }

    /// <summary>
    /// Aggregates the existing listening statistics for one calendar year. No new
    /// data is collected; every value comes from the playback history.
    /// </summary>
    /// <param name="year">Four-digit calendar year.</param>
    /// <param name="topCount">Maximum entries per leading list.</param>
    /// <returns>The year summary, or <see langword="null"/> for an unsupported year.</returns>
    public YearInReviewSummary? GetYearInReview(int year, int topCount = 5)
    {
        if (year is < 1900 or > 9999)
            return null;
        topCount = Math.Clamp(topCount, 1, 50);
        var start = new DateTimeOffset(new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Local));
        var end = start.AddYears(1);
        var startUnix = start.ToUnixTimeSeconds();
        var endUnix = end.ToUnixTimeSeconds();
        return new YearInReviewSummary(
            year,
            GetTotalListeningSeconds(startUnix, endUnix),
            GetActiveListeningDays(startUnix, endUnix),
            GetMonthlyListeningSeconds(startUnix, endUnix),
            GetTopGenres(topCount, startUnix, endUnix),
            GetTopAlbums(topCount, startUnix, endUnix),
            GetTopArtists(topCount, startUnix, endUnix));
    }

    /// <summary>Returns the local calendar years with recorded playback.</summary>
    /// <returns>Distinct years that contain listening time, newest first.</returns>
    public List<int> GetListeningYears()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT DISTINCT CAST(strftime('%Y', started_at, 'unixepoch', 'localtime') AS INTEGER) AS year
            FROM play_history
            WHERE profile_id = $profile AND position_seconds > 0
            ORDER BY year DESC;
            """;
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<int>();
        while (reader.Read())
            result.Add(reader.GetInt32(0));
        return result;
    }

    /// <summary>Counts local calendar days with recorded listening inside a range.</summary>
    /// <param name="sinceUnix">Inclusive lower Unix-time bound.</param>
    /// <param name="untilUnix">Exclusive upper Unix-time bound.</param>
    /// <returns>The number of distinct local calendar days with listening time.</returns>
    public int GetActiveListeningDays(long sinceUnix, long untilUnix)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM (
                SELECT DISTINCT strftime('%Y-%m-%d', started_at, 'unixepoch', 'localtime') AS day
                FROM play_history
                WHERE profile_id = $profile AND position_seconds > 0
                  AND started_at >= $start AND started_at < $end);
            """;
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        cmd.Parameters.AddWithValue("$start", sinceUnix);
        cmd.Parameters.AddWithValue("$end", untilUnix);
        return Convert.ToInt32(cmd.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture);
    }

    /// <summary>Aggregates listened seconds per local calendar month inside a range.</summary>
    /// <param name="sinceUnix">Inclusive lower Unix-time bound.</param>
    /// <param name="untilUnix">Exclusive upper Unix-time bound.</param>
    /// <returns>Twelve entries from January through December.</returns>
    public IReadOnlyList<double> GetMonthlyListeningSeconds(long sinceUnix, long untilUnix)
    {
        var result = new double[12];
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT CAST(strftime('%m', started_at, 'unixepoch', 'localtime') AS INTEGER) AS month,
                   SUM(COALESCE(position_seconds, 0)) AS secs
            FROM play_history
            WHERE profile_id = $profile AND position_seconds > 0
              AND started_at >= $start AND started_at < $end
            GROUP BY month;
            """;
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        cmd.Parameters.AddWithValue("$start", sinceUnix);
        cmd.Parameters.AddWithValue("$end", untilUnix);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var month = reader.GetInt32(0);
            if (month is >= 1 and <= 12)
                result[month - 1] = reader.GetDouble(1);
        }
        return result;
    }

    /// <summary>Returns the albums whose tracks were added most recently.</summary>
    /// <param name="limit">Maximum number of albums to return.</param>
    /// <returns>Compact recent-album rows ordered by newest track addition.</returns>
    public List<RecentAlbumInfo> GetRecentAlbums(int limit = 12)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            WITH recent AS (
                SELECT album_id,
                       MAX(COALESCE(added_at, 0)) AS last_added
                FROM tracks
                WHERE album_id IS NOT NULL
                GROUP BY album_id
                ORDER BY last_added DESC
                LIMIT $limit
            )
            SELECT a.id,
                   COALESCE(a.title, '')  AS title,
                   COALESCE(ar.name, '')  AS artist,
                   art.thumb_96_path,
                   a.artist_id,
                   recent.last_added,
                   COALESCE(a.is_favorite, 0) AS is_favorite,
                   COALESCE(art.thumb_320_path, art.original_path) AS artwork_path
            FROM recent
            JOIN albums a       ON a.id = recent.album_id
            LEFT JOIN artists  ar  ON ar.id  = a.artist_id
            LEFT JOIN artworks art ON art.id  = a.artwork_id
            ORDER BY recent.last_added DESC;
            """;
        cmd.Parameters.AddWithValue("$limit", limit);
        using var r = cmd.ExecuteReader();
        var result = new List<RecentAlbumInfo>();
        while (r.Read())
            result.Add(new RecentAlbumInfo(
                r.GetInt64(0), r.GetString(1), r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.IsDBNull(4) ? null : r.GetInt64(4),
                r.IsDBNull(5) ? 0 : r.GetInt64(5),
                !r.IsDBNull(6) && r.GetInt64(6) != 0,
                r.IsDBNull(7) ? null : r.GetString(7)));
        return result;
    }

    /// <summary>Loads one ordered page of compact track rows with active-profile personal state directly in SQLite.</summary>
    /// <param name="page">Zero-based page index.</param>
    /// <param name="pageSize">Positive maximum number of rows to return.</param>
    /// <returns>The requested track page ordered by display title.</returns>
    public List<TrackListInfo> GetTrackListPage(int page, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(page);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT
                path, file_name, title, artist, album, album_artist, genre, format, bitrate,
                duration, sort_title, id, COALESCE((SELECT ps.is_favorite FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), is_favorite), year, track_number, track_total,
                disc_number, disc_total, sample_rate, bit_depth, channels, composer, bpm,
                file_size, added_at, replay_gain_track, replay_gain_album, artist_id, album_id,
                COALESCE((SELECT ps.user_rating FROM profile_track_state ps WHERE ps.profile_id = $profile AND ps.track_id = tracks.id), user_rating), musicbrainz_rating, musicbrainz_rating_votes, musicbrainz_track_id,
                musicbrainz_rating_fetched_at, musicbrainz_genres, musicbrainz_tags,
                (SELECT af.camelot_key FROM track_audio_features af
                 WHERE af.track_id = tracks.id AND af.version = {AudioFeatureAnalysisService.CurrentVersion})
            FROM tracks
            ORDER BY COALESCE(sort_title, title, file_name) COLLATE NOCASE
            LIMIT $limit OFFSET $offset;
            """;
        Add(cmd, "$limit", pageSize);
        Add(cmd, "$offset", checked(page * pageSize));
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<TrackListInfo>(pageSize);
        while (reader.Read())
            result.Add(MapTrackListInfo(reader));
        return result;
    }

    /// <summary>Returns compact metadata for every indexed physical or virtual audio track.</summary>
    /// <returns>Tracks suitable for grouping into physical album-folder candidates.</returns>
    public List<MetadataRepairTrack> GetMetadataRepairTracks()
    {
        using var command = _conn.CreateCommand();
        command.CommandText = """
            SELECT t.id, t.path, COALESCE(NULLIF(t.source_path, ''), t.path),
                   t.title, t.artist, t.album, t.album_artist, t.duration, t.track_number, t.disc_number,
                   t.replay_gain_track, t.musicbrainz_track_id, t.track_total, t.disc_total,
                   CASE WHEN a.artwork_id IS NULL THEN 0 ELSE 1 END, ar.image_path
                   , t.acoustid_fingerprint, t.file_size
            FROM tracks t
            LEFT JOIN albums a ON a.id = t.album_id
            LEFT JOIN artists ar ON ar.id = a.artist_id
            ORDER BY COALESCE(NULLIF(t.source_path, ''), t.path);
            """;
        using var reader = command.ExecuteReader();
        var result = new List<MetadataRepairTrack>();
        while (reader.Read())
        {
            result.Add(new MetadataRepairTrack(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetDouble(7),
                reader.IsDBNull(8) ? null : reader.GetInt32(8),
                reader.IsDBNull(9) ? null : reader.GetInt32(9),
                reader.IsDBNull(10) ? null : reader.GetString(10),
                reader.IsDBNull(11) ? null : reader.GetString(11),
                reader.IsDBNull(12) ? null : reader.GetInt32(12),
                reader.IsDBNull(13) ? null : reader.GetInt32(13),
                reader.GetInt32(14) != 0,
                reader.IsDBNull(15) ? null : reader.GetString(15),
                reader.IsDBNull(16) ? null : reader.GetString(16),
                reader.IsDBNull(17) ? null : reader.GetInt64(17)));
        }
        return result;
    }

    /// <summary>
    /// Stores library-only metadata corrections, reapplies them to the affected tracks,
    /// and rebuilds album assignments without modifying media-file tags.
    /// </summary>
    /// <param name="overrides">Confirmed per-track metadata corrections.</param>
    public void ApplyTrackMetadataOverrides(IReadOnlyList<TrackMetadataOverride> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        if (overrides.Count == 0)
            return;

        using (var transaction = _conn.BeginTransaction())
        {
            foreach (var item in overrides)
            {
                using var command = _conn.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT INTO track_metadata_overrides(
                        path, title, artist, album_artist, album,
                        track_number, track_total, disc_number, disc_total,
                        musicbrainz_track_id, musicbrainz_release_id, musicbrainz_artist_id)
                    VALUES(
                        $path, $title, $artist, $album_artist, $album,
                        $track_number, $track_total, $disc_number, $disc_total,
                        $musicbrainz_track_id, $musicbrainz_release_id, $musicbrainz_artist_id)
                    ON CONFLICT(path) DO UPDATE SET
                        title = excluded.title,
                        artist = excluded.artist,
                        album_artist = excluded.album_artist,
                        album = excluded.album,
                        track_number = excluded.track_number,
                        track_total = excluded.track_total,
                        disc_number = excluded.disc_number,
                        disc_total = excluded.disc_total,
                        musicbrainz_track_id = excluded.musicbrainz_track_id,
                        musicbrainz_release_id = excluded.musicbrainz_release_id,
                        musicbrainz_artist_id = excluded.musicbrainz_artist_id;
                    """;
                Add(command, "$path", item.Path);
                Add(command, "$title", (object?)item.Title ?? DBNull.Value);
                Add(command, "$artist", (object?)item.Artist ?? DBNull.Value);
                Add(command, "$album_artist", (object?)item.AlbumArtist ?? DBNull.Value);
                Add(command, "$album", (object?)item.Album ?? DBNull.Value);
                Add(command, "$track_number", (object?)item.TrackNumber ?? DBNull.Value);
                Add(command, "$track_total", (object?)item.TrackTotal ?? DBNull.Value);
                Add(command, "$disc_number", (object?)item.DiscNumber ?? DBNull.Value);
                Add(command, "$disc_total", (object?)item.DiscTotal ?? DBNull.Value);
                Add(command, "$musicbrainz_track_id", (object?)item.MusicBrainzTrackId ?? DBNull.Value);
                Add(command, "$musicbrainz_release_id", (object?)item.MusicBrainzReleaseId ?? DBNull.Value);
                Add(command, "$musicbrainz_artist_id", (object?)item.MusicBrainzArtistId ?? DBNull.Value);
                command.ExecuteNonQuery();

                var artistId = string.IsNullOrWhiteSpace(item.Artist)
                    ? (long?)null
                    : EnsureArtist(item.Artist, item.MusicBrainzArtistId, transaction);
                if (!string.IsNullOrWhiteSpace(item.AlbumArtist))
                    EnsureArtist(item.AlbumArtist, item.MusicBrainzArtistId, transaction);
                using var update = _conn.CreateCommand();
                update.Transaction = transaction;
                update.CommandText = """
                    UPDATE tracks
                    SET title = COALESCE($title, title),
                        sort_title = CASE WHEN $title IS NULL THEN sort_title ELSE NULL END,
                        artist = COALESCE($artist, artist),
                        sort_artist = CASE WHEN $artist IS NULL THEN sort_artist ELSE NULL END,
                        album_artist = COALESCE($album_artist, album_artist),
                        sort_album_artist = CASE WHEN $album_artist IS NULL THEN sort_album_artist ELSE NULL END,
                        album = COALESCE($album, album),
                        sort_album = CASE WHEN $album IS NULL THEN sort_album ELSE NULL END,
                        track_number = COALESCE($track_number, track_number),
                        track_total = COALESCE($track_total, track_total),
                        disc_number = COALESCE($disc_number, disc_number),
                        disc_total = COALESCE($disc_total, disc_total),
                        musicbrainz_track_id = COALESCE($musicbrainz_track_id, musicbrainz_track_id),
                        musicbrainz_release_id = COALESCE($musicbrainz_release_id, musicbrainz_release_id),
                        musicbrainz_artist_id = COALESCE($musicbrainz_artist_id, musicbrainz_artist_id),
                        album_artist_inferred = 0,
                        artist_id = COALESCE($artist_id, artist_id)
                    WHERE path = $path;
                    """;
                Add(update, "$path", item.Path);
                Add(update, "$title", (object?)item.Title ?? DBNull.Value);
                Add(update, "$artist", (object?)item.Artist ?? DBNull.Value);
                Add(update, "$album_artist", (object?)item.AlbumArtist ?? DBNull.Value);
                Add(update, "$album", (object?)item.Album ?? DBNull.Value);
                Add(update, "$track_number", (object?)item.TrackNumber ?? DBNull.Value);
                Add(update, "$track_total", (object?)item.TrackTotal ?? DBNull.Value);
                Add(update, "$disc_number", (object?)item.DiscNumber ?? DBNull.Value);
                Add(update, "$disc_total", (object?)item.DiscTotal ?? DBNull.Value);
                Add(update, "$musicbrainz_track_id", (object?)item.MusicBrainzTrackId ?? DBNull.Value);
                Add(update, "$musicbrainz_release_id", (object?)item.MusicBrainzReleaseId ?? DBNull.Value);
                Add(update, "$musicbrainz_artist_id", (object?)item.MusicBrainzArtistId ?? DBNull.Value);
                Add(update, "$artist_id", (object?)artistId ?? DBNull.Value);
                update.ExecuteNonQuery();
            }
            transaction.Commit();
        }

        _trackMetadataOverrides = null;
        RebuildAlbumsFromAlbumArtists();
    }

    private Dictionary<string, TrackMetadataOverride> GetTrackMetadataOverrides()
    {
        if (_trackMetadataOverrides is not null)
            return _trackMetadataOverrides;
        var result = new Dictionary<string, TrackMetadataOverride>(StringComparer.OrdinalIgnoreCase);
        using var command = _conn.CreateCommand();
        command.CommandText = """
            SELECT path, title, artist, album_artist, album,
                   track_number, track_total, disc_number, disc_total,
                   musicbrainz_track_id, musicbrainz_release_id, musicbrainz_artist_id
            FROM track_metadata_overrides;
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var item = new TrackMetadataOverride(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetInt32(5),
                reader.IsDBNull(6) ? null : reader.GetInt32(6),
                reader.IsDBNull(7) ? null : reader.GetInt32(7),
                reader.IsDBNull(8) ? null : reader.GetInt32(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetString(10),
                reader.IsDBNull(11) ? null : reader.GetString(11));
            result[item.Path] = item;
        }
        _trackMetadataOverrides = result;
        return result;
    }

    private static void ApplyTrackMetadataOverride(TrackRecord track, TrackMetadataOverride item)
    {
        track.Title = item.Title ?? track.Title;
        track.Artist = item.Artist ?? track.Artist;
        track.AlbumArtist = item.AlbumArtist ?? track.AlbumArtist;
        track.Album = item.Album ?? track.Album;
        track.TrackNumber = item.TrackNumber ?? track.TrackNumber;
        track.TrackTotal = item.TrackTotal ?? track.TrackTotal;
        track.DiscNumber = item.DiscNumber ?? track.DiscNumber;
        track.DiscTotal = item.DiscTotal ?? track.DiscTotal;
        track.MusicBrainzTrackId = item.MusicBrainzTrackId ?? track.MusicBrainzTrackId;
        track.MusicBrainzReleaseId = item.MusicBrainzReleaseId ?? track.MusicBrainzReleaseId;
        track.MusicBrainzArtistId = item.MusicBrainzArtistId ?? track.MusicBrainzArtistId;
        track.AlbumArtistInferred = false;
    }

    /// <summary>Returns compact album-level genre and tempo metadata for recommendations.</summary>
    /// <returns>All albums that contain at least one indexed track.</returns>
    public List<RecommendationAlbumInfo> GetRecommendationAlbums()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            WITH track_stats AS (
                SELECT album_id,
                       GROUP_CONCAT(DISTINCT NULLIF(TRIM(genre), '')) AS genres,
                       AVG(CASE WHEN bpm > 0 THEN bpm END) AS average_bpm
                FROM tracks
                WHERE album_id IS NOT NULL
                GROUP BY album_id
            )
            SELECT a.id,
                   COALESCE(a.title, ''),
                   COALESCE(ar.name, ''),
                   a.artist_id,
                   track_stats.genres,
                   track_stats.average_bpm,
                   COALESCE(art.thumb_320_path, art.original_path),
                   COALESCE(a.is_favorite, 0)
            FROM track_stats
            JOIN albums a ON a.id = track_stats.album_id
            LEFT JOIN artists ar ON ar.id = a.artist_id
            LEFT JOIN artworks art ON art.id = a.artwork_id;
            """;
        Add(cmd, "$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<RecommendationAlbumInfo>();
        while (reader.Read())
        {
            result.Add(new RecommendationAlbumInfo(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetInt64(3),
                reader.IsDBNull(4) ? null : reader.GetString(4).Replace(',', ';'),
                reader.IsDBNull(5) ? null : reader.GetDouble(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.GetInt64(7) != 0));
        }
        return result;
    }

    /// <summary>Returns compact local profiles for provider-neutral similarity vectors.</summary>
    /// <param name="sourceKey">Credential-free source identity attached to each profile.</param>
    /// <param name="offset">Non-negative row offset.</param>
    /// <param name="limit">Bounded maximum row count.</param>
    /// <returns>Indexed tracks with classification, rating, and aggregated history signals.</returns>
    public List<SimilarityTrackProfile> GetSimilarityTrackProfiles(
        string sourceKey = "local",
        int offset = 0,
        int limit = int.MaxValue)
    {
        offset = Math.Max(0, offset);
        limit = Math.Clamp(limit, 1, int.MaxValue);
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT t.id, t.album_id, t.artist, t.genre, t.bpm, t.mood,
                   t.is_favorite, t.user_rating, t.musicbrainz_rating,
                   t.musicbrainz_rating_votes, t.musicbrainz_genres,
                   t.musicbrainz_tags, COALESCE(ph.play_count, 0), ph.last_played_at,
                   af.energy, af.brightness, af.dynamics, af.camelot_key
            FROM tracks t
            LEFT JOIN (
                SELECT track_id, COUNT(*) AS play_count, MAX(started_at) AS last_played_at
                FROM play_history
                WHERE profile_id = $profile AND media_type = 'track' AND track_id IS NOT NULL
                  AND position_seconds > 0
                GROUP BY track_id
            ) ph ON ph.track_id = t.id
            LEFT JOIN track_audio_features af ON af.track_id = t.id AND af.version = $audioFeatureVersion
            ORDER BY t.id
            LIMIT $limit OFFSET $offset;
            """;
        cmd.Parameters.AddWithValue("$limit", limit);
        cmd.Parameters.AddWithValue("$offset", offset);
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        cmd.Parameters.AddWithValue("$audioFeatureVersion", AudioFeatureAnalysisService.CurrentVersion);
        using var reader = cmd.ExecuteReader();
        var result = new List<SimilarityTrackProfile>();
        while (reader.Read())
        {
            result.Add(new SimilarityTrackProfile(
                reader.GetInt64(0),
                sourceKey,
                reader.IsDBNull(1) ? null : reader.GetInt64(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                MusicBrainzGenreMetadata.Combine(
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.IsDBNull(10) ? null : reader.GetString(10),
                    reader.IsDBNull(11) ? null : reader.GetString(11)),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetInt32(6) != 0,
                reader.GetInt32(7),
                reader.IsDBNull(8) ? null : reader.GetDouble(8),
                reader.IsDBNull(9) ? null : reader.GetInt32(9),
                reader.GetInt32(12),
                reader.IsDBNull(13) ? null : reader.GetInt64(13),
                reader.IsDBNull(14) ? null : reader.GetDouble(14),
                reader.IsDBNull(15) ? null : reader.GetDouble(15),
                reader.IsDBNull(16) ? null : reader.GetDouble(16),
                reader.IsDBNull(17) ? null : reader.GetString(17)));
        }
        return result;
    }

    /// <summary>Returns a bounded stable batch whose current acoustic descriptor is missing.</summary>
    /// <param name="limit">Maximum number of candidates.</param>
    /// <returns>Physical provider-local sources ordered by track identifier.</returns>
    public List<AudioFeatureAnalysisCandidate> GetTracksMissingAudioFeatures(int limit = 20)
    {
        limit = Math.Clamp(limit, 1, 500);
        using var command = _conn.CreateCommand();
        command.CommandText = """
            SELECT t.id, COALESCE(NULLIF(t.source_path, ''), t.path),
                   t.segment_start, t.segment_end
            FROM tracks t
            LEFT JOIN track_audio_features af ON af.track_id = t.id AND af.version = $version
            WHERE (af.track_id IS NULL OR af.version <> $version OR
                   (af.energy IS NULL AND af.analyzed_at < $retryBefore))
              AND COALESCE(NULLIF(t.source_path, ''), t.path) NOT LIKE 'http://%'
              AND COALESCE(NULLIF(t.source_path, ''), t.path) NOT LIKE 'https://%'
            ORDER BY t.id
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$version", AudioFeatureAnalysisService.CurrentVersion);
        command.Parameters.AddWithValue("$retryBefore", DateTimeOffset.UtcNow.AddDays(-7).ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var result = new List<AudioFeatureAnalysisCandidate>();
        while (reader.Read())
        {
            result.Add(new AudioFeatureAnalysisCandidate(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : TimeSpan.FromSeconds(reader.GetDouble(2)),
                reader.IsDBNull(3) ? null : TimeSpan.FromSeconds(reader.GetDouble(3))));
        }
        return result;
    }

    /// <summary>Stores one current acoustic descriptor without modifying source media.</summary>
    /// <param name="trackId">Provider-local track identifier.</param>
    /// <param name="descriptor">Versioned normalized descriptor.</param>
    public void SetTrackAudioFeatures(long trackId, AudioFeatureDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        using var command = _conn.CreateCommand();
        command.CommandText = """
            INSERT INTO track_audio_features(track_id, version, energy, brightness, dynamics, analyzed_at, camelot_key)
            VALUES ($trackId, $version, $energy, $brightness, $dynamics, $analyzedAt, $camelotKey)
            ON CONFLICT(track_id) DO UPDATE SET
                version = excluded.version,
                energy = excluded.energy,
                brightness = excluded.brightness,
                dynamics = excluded.dynamics,
                analyzed_at = excluded.analyzed_at,
                camelot_key = excluded.camelot_key;
            """;
        command.Parameters.AddWithValue("$trackId", trackId);
        command.Parameters.AddWithValue("$version", descriptor.Version);
        command.Parameters.AddWithValue("$energy", Math.Clamp(descriptor.Energy, 0d, 1d));
        command.Parameters.AddWithValue("$brightness", Math.Clamp(descriptor.Brightness, 0d, 1d));
        command.Parameters.AddWithValue("$dynamics", Math.Clamp(descriptor.Dynamics, 0d, 1d));
        command.Parameters.AddWithValue("$analyzedAt", descriptor.AnalyzedAt);
        command.Parameters.AddWithValue(
            "$camelotKey",
            descriptor.Key is { } key ? key.Label : DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Records an unsuccessful descriptor attempt to prevent a tight retry loop.</summary>
    /// <param name="trackId">Provider-local track identifier.</param>
    public void SetTrackAudioFeatureFailure(long trackId)
    {
        using var command = _conn.CreateCommand();
        command.CommandText = """
            INSERT INTO track_audio_features(track_id, version, energy, brightness, dynamics, analyzed_at, camelot_key)
            VALUES ($trackId, $version, NULL, NULL, NULL, $analyzedAt, NULL)
            ON CONFLICT(track_id) DO UPDATE SET
                version = excluded.version,
                energy = NULL,
                brightness = NULL,
                dynamics = NULL,
                analyzed_at = excluded.analyzed_at,
                camelot_key = NULL;
            """;
        command.Parameters.AddWithValue("$trackId", trackId);
        command.Parameters.AddWithValue("$version", AudioFeatureAnalysisService.CurrentVersion);
        command.Parameters.AddWithValue("$analyzedAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        command.ExecuteNonQuery();
    }

    /// <summary>Returns distinct album/artist identities heard within an optional period.</summary>
    /// <param name="sinceUnix">Inclusive lower Unix-time bound, or <see langword="null"/> for all history.</param>
    /// <returns>Distinct history album identities.</returns>
    public List<PlayedAlbumIdentity> GetPlayedAlbumIdentities(long? sinceUnix = null)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT DISTINCT
                   TRIM(COALESCE(a.title, t.album, ph.album, '')),
                   TRIM(COALESCE(ar.name, t.artist, ph.subtitle, ''))
            FROM play_history ph
            LEFT JOIN tracks t ON t.id = ph.track_id
            LEFT JOIN albums a ON a.id = t.album_id
            LEFT JOIN artists ar ON ar.id = COALESCE(a.artist_id, t.artist_id)
            WHERE ph.profile_id = $profile AND ph.position_seconds > 0
              AND COALESCE(a.title, t.album, ph.album, '') <> ''
              AND ($since IS NULL OR ph.started_at >= $since);
            """;
        cmd.Parameters.AddWithValue("$since", (object?)sinceUnix ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        using var reader = cmd.ExecuteReader();
        var result = new List<PlayedAlbumIdentity>();
        while (reader.Read())
            result.Add(new PlayedAlbumIdentity(reader.GetString(0), reader.GetString(1)));
        return result;
    }

    public List<CalendarDayData> GetCalendarData(int year, int month)
    {
        var ym = $"{year:D4}-{month:D2}";

        var dayTotals = new Dictionary<int, double>();
        using (var cmd = _conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT CAST(strftime('%d', started_at, 'unixepoch', 'localtime') AS INTEGER) AS day,
                       SUM(COALESCE(position_seconds, 0)) AS secs
                FROM play_history
                WHERE profile_id = $profile AND strftime('%Y-%m', started_at, 'unixepoch', 'localtime') = $ym
                  AND position_seconds > 0
                GROUP BY day;
                """;
            cmd.Parameters.AddWithValue("$ym", ym);
            cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                dayTotals[r.GetInt32(0)] = r.GetDouble(1);
        }

        var dayGenres = new Dictionary<int, Dictionary<string, double>>();
        using (var cmd = _conn.CreateCommand())
        {
            // COALESCE so remote/Plex tracks (genre stored in play_history.genre)
            // contribute to the per-day genre breakdown like local tracks.
            cmd.CommandText = """
                SELECT CAST(strftime('%d', ph.started_at, 'unixepoch', 'localtime') AS INTEGER) AS day,
                       SUM(COALESCE(ph.position_seconds, 0)) AS secs,
                       COALESCE(t.genre, ph.genre) AS genre
                FROM play_history ph
                LEFT JOIN tracks t ON t.id = ph.track_id
                WHERE ph.profile_id = $profile AND strftime('%Y-%m', ph.started_at, 'unixepoch', 'localtime') = $ym
                  AND ph.position_seconds > 0
                  AND COALESCE(t.genre, ph.genre) IS NOT NULL
                  AND COALESCE(t.genre, ph.genre) != ''
                GROUP BY day, COALESCE(t.genre, ph.genre);
                """;
            cmd.Parameters.AddWithValue("$ym", ym);
            cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                int day = r.GetInt32(0);
                double secs = r.GetDouble(1);
                if (!dayGenres.TryGetValue(day, out var gd))
                    dayGenres[day] = gd = new(StringComparer.OrdinalIgnoreCase);
                foreach (var g in r.GetString(2).Split(';',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    gd[g] = gd.GetValueOrDefault(g) + secs;
            }
        }

        return dayTotals
            .Select(kvp =>
            {
                IReadOnlyList<string> top = dayGenres.TryGetValue(kvp.Key, out var gd)
                    ? gd.OrderByDescending(x => x.Value).Take(3).Select(x => x.Key).ToList()
                    : Array.Empty<string>();
                return new CalendarDayData(kvp.Key, kvp.Value, top);
            })
            .OrderBy(x => x.Day)
            .ToList();
    }

    public List<DailyHistoryEntry> GetHistoryForDay(DateTime date)
    {
        var localDate = DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified);
        var nextLocalDate = localDate.AddDays(1);
        var start = new DateTimeOffset(localDate, TimeZoneInfo.Local.GetUtcOffset(localDate))
            .ToUnixTimeSeconds();
        var end = new DateTimeOffset(nextLocalDate, TimeZoneInfo.Local.GetUtcOffset(nextLocalDate))
            .ToUnixTimeSeconds();

        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT ph.id,
                   ph.track_id,
                   ph.path,
                   ph.started_at,
                   COALESCE(ph.position_seconds, 0),
                   ph.duration_seconds,
                   ph.media_type,
                   COALESCE(t.title, ph.title, t.file_name, ph.path),
                   COALESCE(ar.name, t.artist, ph.subtitle),
                   COALESCE(a.title, t.album, ph.album),
                   t.artist_id,
                   t.album_id,
                   ph.external_id
            FROM play_history ph
            LEFT JOIN tracks t ON t.id = ph.track_id
            LEFT JOIN artists ar ON ar.id = t.artist_id
            LEFT JOIN albums a ON a.id = t.album_id
            WHERE ph.profile_id = $profile AND ph.started_at >= $start
              AND ph.started_at < $end
              AND COALESCE(ph.position_seconds, 0) > 0
            ORDER BY ph.started_at DESC, ph.id DESC;
            """;
        cmd.Parameters.AddWithValue("$start", start);
        cmd.Parameters.AddWithValue("$end", end);
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);

        using var r = cmd.ExecuteReader();
        var result = new List<DailyHistoryEntry>();
        while (r.Read())
        {
            result.Add(new DailyHistoryEntry(
                r.GetInt64(0),
                r.IsDBNull(1) ? null : r.GetInt64(1),
                r.GetString(2),
                DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(3)).LocalDateTime,
                r.GetDouble(4),
                r.IsDBNull(5) ? null : r.GetDouble(5),
                r.GetString(6),
                r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.IsDBNull(9) ? null : r.GetString(9),
                r.IsDBNull(10) ? null : r.GetInt64(10),
                r.IsDBNull(11) ? null : r.GetInt64(11),
                r.IsDBNull(12) ? null : r.GetString(12)));
        }
        return result;
    }

    /// <summary>Returns the most recent play-history entries across all media types.</summary>
    /// <param name="limit">Maximum number of entries to return.</param>
    /// <returns>History entries ordered by start time descending.</returns>
    public List<DailyHistoryEntry> GetRecentHistory(int limit = 20)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
            SELECT ph.id,
                   ph.track_id,
                   ph.path,
                   ph.started_at,
                   COALESCE(ph.position_seconds, 0),
                   ph.duration_seconds,
                   ph.media_type,
                   COALESCE(t.title, ph.title, t.file_name, ph.path),
                   COALESCE(ar.name, t.artist, ph.subtitle),
                   COALESCE(a.title, t.album, ph.album),
                   t.artist_id,
                   t.album_id,
                   ph.external_id
            FROM play_history ph
            LEFT JOIN tracks t ON t.id = ph.track_id
            LEFT JOIN artists ar ON ar.id = t.artist_id
            LEFT JOIN albums a ON a.id = t.album_id
            WHERE ph.profile_id = $profile AND COALESCE(ph.position_seconds, 0) > 0
            ORDER BY ph.started_at DESC, ph.id DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", limit);
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        using var r = cmd.ExecuteReader();
        var result = new List<DailyHistoryEntry>();
        while (r.Read())
        {
            result.Add(new DailyHistoryEntry(
                r.GetInt64(0),
                r.IsDBNull(1) ? null : r.GetInt64(1),
                r.GetString(2),
                DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(3)).LocalDateTime,
                r.GetDouble(4),
                r.IsDBNull(5) ? null : r.GetDouble(5),
                r.GetString(6),
                r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.IsDBNull(9) ? null : r.GetString(9),
                r.IsDBNull(10) ? null : r.GetInt64(10),
                r.IsDBNull(11) ? null : r.GetInt64(11),
                r.IsDBNull(12) ? null : r.GetString(12)));
        }
        return result;
    }

    /// <summary>Aggregates listening time per genre across all playback sources.</summary>
    /// <param name="limit">Maximum number of genres to return.</param>
    /// <param name="sinceUnix">Optional inclusive lower bound on the playback start (Unix seconds); <see langword="null"/> means all time.</param>
    /// <param name="untilUnix">Optional exclusive upper bound on the playback start (Unix seconds); <see langword="null"/> means no upper bound.</param>
    /// <returns>Genres ordered by total play time descending.</returns>
    public List<(string Genre, double Seconds)> GetTopGenres(int limit = 10, long? sinceUnix = null, long? untilUnix = null)
    {
        var agg = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        using var cmd = _conn.CreateCommand();
        // COALESCE so that remote/Plex tracks (no local row, genre captured at
        // playback time in play_history.genre) are included alongside local tracks.
        cmd.CommandText = $"""
            SELECT COALESCE(t.genre, ph.genre) AS genre,
                   SUM(COALESCE(ph.position_seconds, 0)) AS secs
            FROM play_history ph
            LEFT JOIN tracks t ON t.id = ph.track_id
            WHERE ph.profile_id = $profile AND ph.position_seconds > 0
              AND COALESCE(t.genre, ph.genre) IS NOT NULL
              AND COALESCE(t.genre, ph.genre) != ''
              {(sinceUnix.HasValue ? "AND ph.started_at >= $since" : string.Empty)}{(untilUnix.HasValue ? " AND ph.started_at < $until" : string.Empty)}
            GROUP BY COALESCE(t.genre, ph.genre)
            ORDER BY secs DESC;
            """;
        if (sinceUnix.HasValue)
            cmd.Parameters.AddWithValue("$since", sinceUnix.Value);
        if (untilUnix.HasValue)
            cmd.Parameters.AddWithValue("$until", untilUnix.Value);
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            double secs = r.GetDouble(1);
            foreach (var g in r.GetString(0).Split(';',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                agg[g] = agg.GetValueOrDefault(g) + secs;
        }
        return agg.OrderByDescending(x => x.Value).Take(limit)
                  .Select(x => (x.Key, x.Value)).ToList();
    }

    /// <summary>
    /// Aggregates listening time per album across local, remote Orynivo Server, and Plex
    /// playback, merging entries by album title plus artist so the same album from any
    /// source is counted once. Local matches carry their album ID and artwork thumbnail
    /// for in-library navigation; remote/Plex matches carry a representative external ID
    /// and stream path so they can be resolved when clicked.
    /// </summary>
    /// <param name="limit">Maximum number of albums to return.</param>
    /// <param name="sinceUnix">Optional inclusive lower bound on the playback start (Unix seconds); <see langword="null"/> means all time.</param>
    /// <param name="untilUnix">Optional exclusive upper bound on the playback start (Unix seconds); <see langword="null"/> means no upper bound.</param>
    /// <returns>Albums ordered by total play time descending.</returns>
    public List<TopAlbumStat> GetTopAlbums(int limit = 10, long? sinceUnix = null, long? untilUnix = null)
    {
        var agg = new Dictionary<string, TopAlbumAccumulator>(StringComparer.Ordinal);
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT COALESCE(ph.position_seconds, 0) AS secs,
                   COALESCE(a.title, t.album, ph.album) AS album_title,
                   COALESCE(ar.name, t.artist, ph.subtitle) AS artist_name,
                   t.album_id AS local_album_id,
                   a.artist_id AS local_artist_id,
                   ph.external_id AS ext,
                   ph.path AS path,
                   COALESCE(art.thumb_320_path, art.thumb_96_path, art.original_path) AS thumb
            FROM play_history ph
            LEFT JOIN tracks   t   ON t.id = ph.track_id
            LEFT JOIN albums   a   ON a.id = t.album_id
            LEFT JOIN artists  ar  ON ar.id = a.artist_id
            LEFT JOIN artworks art ON art.id = a.artwork_id
            WHERE ph.profile_id = $profile AND ph.media_type = 'track'
              AND COALESCE(ph.position_seconds, 0) > 0
              AND TRIM(COALESCE(a.title, t.album, ph.album, '')) != ''
              {(sinceUnix.HasValue ? "AND ph.started_at >= $since" : string.Empty)}{(untilUnix.HasValue ? " AND ph.started_at < $until" : string.Empty)};
            """;
        if (sinceUnix.HasValue)
            cmd.Parameters.AddWithValue("$since", sinceUnix.Value);
        if (untilUnix.HasValue)
            cmd.Parameters.AddWithValue("$until", untilUnix.Value);
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            double secs = r.GetDouble(0);
            string title = r.GetString(1);
            string artist = r.IsDBNull(2) ? string.Empty : r.GetString(2);
            long? albumId = r.IsDBNull(3) ? null : r.GetInt64(3);
            long? artistId = r.IsDBNull(4) ? null : r.GetInt64(4);
            string? ext = r.IsDBNull(5) ? null : r.GetString(5);
            string? path = r.IsDBNull(6) ? null : r.GetString(6);
            string? thumb = r.IsDBNull(7) ? null : r.GetString(7);

            var key = title.ToLowerInvariant() + "" + artist.ToLowerInvariant();
            if (!agg.TryGetValue(key, out var acc))
                agg[key] = acc = new TopAlbumAccumulator { Title = title, Artist = artist };
            acc.Seconds += secs;
            // Prefer a local match (album ID + thumbnail) as the representative identity;
            // otherwise keep the first remote/Plex external ID and path for resolution.
            if (albumId.HasValue && !acc.LocalAlbumId.HasValue)
            {
                acc.LocalAlbumId = albumId;
                acc.LocalArtistId = artistId;
                acc.ThumbPath = thumb;
            }
            acc.ExternalId ??= ext;
            acc.Path ??= path;
        }

        return agg.Values
            .OrderByDescending(a => a.Seconds)
            .Take(limit)
            .Select(a => new TopAlbumStat(
                a.Title, a.Artist, a.Seconds,
                a.LocalAlbumId, a.LocalArtistId, a.ThumbPath, a.ExternalId, a.Path))
            .ToList();
    }

    /// <summary>
    /// Aggregates listening time per artist across local, remote Orynivo Server, and Plex
    /// playback, merging entries by display name. Local matches carry their artist ID for
    /// in-library navigation; remote/Plex matches carry a representative external ID and
    /// stream path so they can be resolved when clicked.
    /// </summary>
    /// <param name="limit">Maximum number of artists to return.</param>
    /// <param name="sinceUnix">Optional inclusive lower bound on the playback start (Unix seconds); <see langword="null"/> means all time.</param>
    /// <param name="untilUnix">Optional exclusive upper bound on the playback start (Unix seconds); <see langword="null"/> means no upper bound.</param>
    /// <returns>Artists ordered by total play time descending.</returns>
    public List<TopArtistStat> GetTopArtists(int limit = 10, long? sinceUnix = null, long? untilUnix = null)
    {
        var agg = new Dictionary<string, TopArtistAccumulator>(StringComparer.Ordinal);
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT COALESCE(ph.position_seconds, 0) AS secs,
                   COALESCE(ar.name, t.artist, ph.subtitle) AS artist_name,
                   t.artist_id AS local_artist_id,
                   ph.external_id AS ext,
                   ph.path AS path
            FROM play_history ph
            LEFT JOIN tracks  t  ON t.id = ph.track_id
            LEFT JOIN artists ar ON ar.id = t.artist_id
            WHERE ph.profile_id = $profile AND ph.media_type = 'track'
              AND COALESCE(ph.position_seconds, 0) > 0
              AND TRIM(COALESCE(ar.name, t.artist, ph.subtitle, '')) != ''
              {(sinceUnix.HasValue ? "AND ph.started_at >= $since" : string.Empty)}{(untilUnix.HasValue ? " AND ph.started_at < $until" : string.Empty)};
            """;
        if (sinceUnix.HasValue)
            cmd.Parameters.AddWithValue("$since", sinceUnix.Value);
        if (untilUnix.HasValue)
            cmd.Parameters.AddWithValue("$until", untilUnix.Value);
        cmd.Parameters.AddWithValue("$profile", ActiveProfileId);

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            double secs = r.GetDouble(0);
            string name = r.GetString(1);
            long? artistId = r.IsDBNull(2) ? null : r.GetInt64(2);
            string? ext = r.IsDBNull(3) ? null : r.GetString(3);
            string? path = r.IsDBNull(4) ? null : r.GetString(4);

            var key = name.ToLowerInvariant();
            if (!agg.TryGetValue(key, out var acc))
                agg[key] = acc = new TopArtistAccumulator { Name = name };
            acc.Seconds += secs;
            if (artistId.HasValue && !acc.LocalArtistId.HasValue)
                acc.LocalArtistId = artistId;
            acc.ExternalId ??= ext;
            acc.Path ??= path;
        }

        return agg.Values
            .OrderByDescending(a => a.Seconds)
            .Take(limit)
            .Select(a => new TopArtistStat(a.Name, a.Seconds, a.LocalArtistId, a.ExternalId, a.Path))
            .ToList();
    }

    /// <summary>Mutable accumulator used while aggregating <see cref="GetTopAlbums"/>.</summary>
    private sealed class TopAlbumAccumulator
    {
        /// <summary>Gets or sets the album display title.</summary>
        public string Title { get; set; } = string.Empty;
        /// <summary>Gets or sets the album artist display name.</summary>
        public string Artist { get; set; } = string.Empty;
        /// <summary>Gets or sets the accumulated listened seconds.</summary>
        public double Seconds { get; set; }
        /// <summary>Gets or sets the local album identifier when matched.</summary>
        public long? LocalAlbumId { get; set; }
        /// <summary>Gets or sets the local album-artist identifier when known.</summary>
        public long? LocalArtistId { get; set; }
        /// <summary>Gets or sets the local artwork thumbnail path when available.</summary>
        public string? ThumbPath { get; set; }
        /// <summary>Gets or sets the representative external identifier for remote/Plex resolution.</summary>
        public string? ExternalId { get; set; }
        /// <summary>Gets or sets the representative playback path for remote/Plex resolution.</summary>
        public string? Path { get; set; }
    }

    /// <summary>Mutable accumulator used while aggregating <see cref="GetTopArtists"/>.</summary>
    private sealed class TopArtistAccumulator
    {
        /// <summary>Gets or sets the artist display name.</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>Gets or sets the accumulated listened seconds.</summary>
        public double Seconds { get; set; }
        /// <summary>Gets or sets the local artist identifier when matched.</summary>
        public long? LocalArtistId { get; set; }
        /// <summary>Gets or sets the representative external identifier for remote/Plex resolution.</summary>
        public string? ExternalId { get; set; }
        /// <summary>Gets or sets the representative playback path for remote/Plex resolution.</summary>
        public string? Path { get; set; }
    }

    public void Dispose() => _conn.Dispose();
}
