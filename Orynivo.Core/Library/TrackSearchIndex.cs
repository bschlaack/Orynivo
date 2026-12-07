using Lucene.Net.Analysis;
using Lucene.Net.Analysis.De;
using Lucene.Net.Analysis.TokenAttributes;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using System.IO;
using IOPath = System.IO.Path;
using IODirectory = System.IO.Directory;

namespace Orynivo.Library;

/// <summary>Category-split search results returned by <see cref="TrackSearchIndex.SearchByCategory"/>.</summary>
/// <param name="Tracks">Track-field hits.</param>
/// <param name="Albums">Album-field hits.</param>
/// <param name="Artists">Track-artist-field hits.</param>
/// <param name="AlbumArtists">Album-artist-field hits.</param>
public sealed record SearchResultIds(
    SearchHitIds Tracks,
    SearchHitIds Albums,
    SearchHitIds Artists,
    SearchHitIds AlbumArtists);

/// <summary>Ordered list of database IDs and their Lucene relevance scores from a single-category search.</summary>
/// <param name="Ids">Database IDs in score-descending order.</param>
/// <param name="Scores">Relevance score keyed by database ID.</param>
public sealed record SearchHitIds(List<long> Ids, IReadOnlyDictionary<long, float> Scores);

/// <summary>
/// Manages a Lucene.NET full-text index under <c>%LOCALAPPDATA%\Orynivo\search-index\</c>.
/// Supports partial-word matching and German umlaut/eszett normalisation across title, album, and artist fields.
/// </summary>
public static class TrackSearchIndex
{
    private const LuceneVersion Version = LuceneVersion.LUCENE_48;
    private const string SchemaVersion = "search-fields-v6-musicbrainz-genres";

    private static string Root => AppPaths.GetDataPath("search-index");

    /// <summary>Returns <see langword="true"/> when the index directory exists and contains files.</summary>
    public static bool Exists()
        => IODirectory.Exists(Root) && IODirectory.EnumerateFiles(Root).Any();

    /// <summary>Returns <see langword="true"/> when the index contains no documents.</summary>
    public static bool IsEmpty()
    {
        if (!Exists())
            return true;

        using var directory = FSDirectory.Open(Root);
        if (!DirectoryReader.IndexExists(directory))
            return true;

        using var reader = DirectoryReader.Open(directory);
        return reader.NumDocs == 0;
    }

    /// <summary>Returns <see langword="true"/> when the index schema version matches the current version.</summary>
    public static bool IsCurrent()
    {
        if (IsEmpty())
            return false;

        using var directory = FSDirectory.Open(Root);
        using var reader = DirectoryReader.Open(directory);
        if (reader.MaxDoc == 0)
            return false;

        var doc = reader.Document(0);
        return doc.Get("schema") == SchemaVersion;
    }

    /// <summary>Deletes the existing index and rebuilds it from <paramref name="tracks"/>.</summary>
    /// <param name="tracks">All tracks to index.</param>
    /// <param name="progress">Optional callback receiving (current, total, fileName).</param>
    public static void Rebuild(
        IEnumerable<TrackRecord> tracks,
        Action<int, int, string?>? progress = null)
    {
        var trackList = tracks as IReadOnlyList<TrackRecord> ?? tracks.ToList();
        if (IODirectory.Exists(Root))
            IODirectory.Delete(Root, recursive: true);

        IODirectory.CreateDirectory(Root);
        using var directory = FSDirectory.Open(Root);
        using var analyzer = CreateAnalyzer();
        var config = new IndexWriterConfig(Version, analyzer);
        using var writer = new IndexWriter(directory, config);
        for (var index = 0; index < trackList.Count; index++)
        {
            var track = trackList[index];
            writer.AddDocument(ToDocument(track));
            if (progress is not null &&
                (index == trackList.Count - 1 || index % 100 == 0))
            {
                progress(index + 1, trackList.Count, track.FileName);
            }
        }
        writer.Commit();
    }

    /// <summary>Upserts index documents for the given tracks without a full rebuild.</summary>
    /// <param name="tracks">Tracks to add or update.</param>
    public static void UpdateMany(IEnumerable<TrackRecord> tracks)
    {
        IODirectory.CreateDirectory(Root);
        using var directory = FSDirectory.Open(Root);
        using var analyzer = CreateAnalyzer();
        var config = new IndexWriterConfig(Version, analyzer);
        using var writer = new IndexWriter(directory, config);
        foreach (var track in tracks)
            writer.UpdateDocument(new Term("path", track.Path), ToDocument(track));
        writer.Commit();
    }

    /// <summary>Removes index documents for the specified absolute file paths.</summary>
    /// <param name="paths">File paths whose documents should be deleted.</param>
    public static void RemovePaths(IEnumerable<string> paths)
    {
        var pathList = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (pathList.Count == 0 || !Exists())
            return;

        using var directory = FSDirectory.Open(Root);
        using var analyzer = CreateAnalyzer();
        var config = new IndexWriterConfig(Version, analyzer);
        using var writer = new IndexWriter(directory, config);
        foreach (var path in pathList)
            writer.DeleteDocuments(new Term("path", path));
        writer.Commit();
    }

    /// <summary>
    /// Removes index documents for paths under <paramref name="rootPath"/> that are not in
    /// <paramref name="existingPaths"/>, keeping the index consistent after a rescan.
    /// </summary>
    /// <param name="rootPath">Library root that was scanned.</param>
    /// <param name="existingPaths">Paths still present on disk after the scan.</param>
    public static void RemoveMissingUnderRoot(string rootPath, IEnumerable<string> existingPaths)
    {
        if (!Exists())
            return;

        var existing = new HashSet<string>(existingPaths, StringComparer.OrdinalIgnoreCase);
        using var directory = FSDirectory.Open(Root);
        using var analyzer = CreateAnalyzer();
        var config = new IndexWriterConfig(Version, analyzer);
        using var writer = new IndexWriter(directory, config);
        using var reader = DirectoryReader.Open(directory);
        for (var i = 0; i < reader.MaxDoc; i++)
        {
            var doc = reader.Document(i);
            var path = doc.Get("path");
            if (string.IsNullOrWhiteSpace(path))
                continue;
            var relative = IOPath.GetRelativePath(rootPath, path);
            if (relative == ".." ||
                relative.StartsWith($"..{IOPath.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                IOPath.IsPathRooted(relative))
                continue;
            if (existing.Contains(path))
                continue;

            writer.DeleteDocuments(new Term("path", path));
        }
        writer.Commit();
    }

    /// <summary>Searches all index fields and returns matching track database IDs in relevance order.</summary>
    /// <param name="queryText">Free-text query; partial words are matched.</param>
    /// <param name="maxResults">Maximum number of results to return.</param>
    public static List<long> Search(string queryText, int maxResults = 500)
    {
        if (string.IsNullOrWhiteSpace(queryText) || !Exists())
            return [];

        using var directory = FSDirectory.Open(Root);
        using var reader = DirectoryReader.Open(directory);
        var searcher = new IndexSearcher(reader);
        using var analyzer = CreateAnalyzer();
        var query = BuildPartialWordQuery(analyzer, ["all"], queryText);
        if (query is null)
            return [];

        var hits = searcher.Search(query, maxResults).ScoreDocs;
        var result = new List<long>(hits.Length);
        foreach (var hit in hits)
        {
            var doc = searcher.Doc(hit.Doc);
            if (long.TryParse(doc.Get("id"), out var id))
                result.Add(id);
        }
        return result;
    }

    /// <summary>
    /// Searches the index per category (tracks, albums, artists) and returns scored IDs for each.
    /// </summary>
    /// <param name="queryText">Free-text query; partial words are matched.</param>
    /// <param name="maxResults">Maximum results per category.</param>
    public static SearchResultIds SearchByCategory(string queryText, int maxResults = 500)
    {
        if (string.IsNullOrWhiteSpace(queryText) || !Exists())
            return new SearchResultIds(EmptyHits(), EmptyHits(), EmptyHits(), EmptyHits());

        using var directory = FSDirectory.Open(Root);
        using var reader = DirectoryReader.Open(directory);
        var searcher = new IndexSearcher(reader);
        using var analyzer = CreateAnalyzer();

        return new SearchResultIds(
            SearchInFields(searcher, analyzer, ["title", "artist", "album"], queryText, maxResults),
            SearchInFields(searcher, analyzer, ["album", "album_artist"], queryText, maxResults),
            SearchInFields(searcher, analyzer, ["artist"], queryText, maxResults),
            SearchInFields(searcher, analyzer, ["album_artist"], queryText, maxResults));
    }

    /// <summary>Streams track-category hits in bounded relevance-ordered batches.</summary>
    /// <param name="queryText">Free-text query; partial words are matched.</param>
    /// <param name="batchSize">Maximum Lucene hits in each batch.</param>
    /// <param name="cancellationToken">Token that abandons the current search.</param>
    /// <returns>Successive batches of track IDs and relevance scores.</returns>
    public static IEnumerable<SearchHitIds> SearchTrackBatches(
        string queryText, int batchSize = 500, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(queryText) || !Exists())
            yield break;

        using var directory = FSDirectory.Open(Root);
        using var reader = DirectoryReader.Open(directory);
        var searcher = new IndexSearcher(reader);
        using var analyzer = CreateAnalyzer();
        var query = BuildPartialWordQuery(analyzer, ["title", "artist", "album"], queryText);
        if (query is null)
            yield break;

        foreach (var batch in SearchBatches(searcher, query, batchSize, cancellationToken))
            yield return batch;
    }

    /// <summary>Pages one Lucene query without collecting its complete match set.</summary>
    /// <param name="searcher">Searcher owning the current index snapshot.</param>
    /// <param name="query">Query to page in score order.</param>
    /// <param name="batchSize">Maximum Lucene hits in each page.</param>
    /// <param name="cancellationToken">Token that abandons paging.</param>
    /// <returns>Successive batches of IDs and relevance scores.</returns>
    internal static IEnumerable<SearchHitIds> SearchBatches(
        IndexSearcher searcher, Query query, int batchSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ScoreDoc? after = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hits = searcher.SearchAfter(after, query, batchSize).ScoreDocs;
            if (hits.Length == 0)
                yield break;

            var result = new List<long>(hits.Length);
            var scores = new Dictionary<long, float>(hits.Length);
            foreach (var hit in hits)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var doc = searcher.Doc(hit.Doc);
                if (long.TryParse(doc.Get("id"), out var id))
                {
                    result.Add(id);
                    scores[id] = hit.Score;
                }
            }
            yield return new SearchHitIds(result, scores);
            after = hits[^1];
            if (hits.Length < batchSize)
                yield break;
        }
    }

    private static Document ToDocument(TrackRecord t)
    {
        var doc = new Document
        {
            new StringField("id", t.Id.ToString(), Field.Store.YES),
            new StringField("path", t.Path, Field.Store.YES),
            new StringField("schema", SchemaVersion, Field.Store.YES),
            new TextField("title", BuildTitleText(t), Field.Store.NO),
            new TextField("album", BuildAlbumText(t), Field.Store.NO),
            new TextField("artist", BuildArtistText(t), Field.Store.NO),
            new TextField("album_artist", BuildAlbumArtistText(t), Field.Store.NO),
            new TextField("all", BuildAllText(t), Field.Store.NO)
        };
        return doc;
    }

    private static SearchHitIds SearchInFields(
        IndexSearcher searcher,
        Analyzer analyzer,
        string[] fieldNames,
        string queryText,
        int maxResults)
    {
        var query = BuildPartialWordQuery(analyzer, fieldNames, queryText);
        if (query is null)
            return EmptyHits();

        var hits = searcher.Search(query, maxResults).ScoreDocs;
        var result = new List<long>(hits.Length);
        var scores = new Dictionary<long, float>();
        foreach (var hit in hits)
        {
            var doc = searcher.Doc(hit.Doc);
            if (long.TryParse(doc.Get("id"), out var id))
            {
                result.Add(id);
                scores[id] = hit.Score;
            }
        }
        return new SearchHitIds(result, scores);
    }

    private static SearchHitIds EmptyHits()
        => new([], new Dictionary<long, float>());

    private static Analyzer CreateAnalyzer()
        => new GermanAnalyzer(Version);

    /// <summary>
    /// Builds a partial-word query whose individual search terms may match different fields.
    /// Every analysed term must occur in at least one supplied field, allowing combined
    /// artist/title searches such as <c>A-Ha Take on Me</c>.
    /// </summary>
    /// <param name="analyzer">Analyzer used to tokenize and normalize the query.</param>
    /// <param name="fieldNames">Fields searched for every token.</param>
    /// <param name="queryText">User-entered free-text query.</param>
    /// <returns>The Lucene query, or <see langword="null"/> when no searchable terms remain.</returns>
    internal static Query? BuildPartialWordQuery(Analyzer analyzer, string[] fieldNames, string queryText)
    {
        var outer = new BooleanQuery();
        if (fieldNames.Length == 0)
            return null;

        var terms = AnalyzeTerms(analyzer, fieldNames[0], ExpandGermanUmlautVariants(queryText));
        foreach (var term in terms)
        {
            var termAcrossFields = new BooleanQuery();
            foreach (var fieldName in fieldNames)
                termAcrossFields.Add(new WildcardQuery(new Term(fieldName, $"*{term}*")), Occur.SHOULD);
            outer.Add(termAcrossFields, Occur.MUST);
        }

        return outer.Clauses.Count == 0 ? null : outer;
    }

    private static List<string> AnalyzeTerms(Analyzer analyzer, string fieldName, string text)
    {
        var result = new List<string>();
        using var reader = new StringReader(text);
        using var stream = analyzer.GetTokenStream(fieldName, reader);
        var termAttribute = stream.AddAttribute<ICharTermAttribute>();
        stream.Reset();
        while (stream.IncrementToken())
        {
            var term = termAttribute.ToString();
            if (!string.IsNullOrWhiteSpace(term))
                result.Add(term);
        }
        stream.End();
        return result.Distinct(StringComparer.Ordinal).ToList();
    }

    private static string ExpandGermanUmlautVariants(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;

        var expanded = value
            .Replace("Ä", "Ae", StringComparison.Ordinal)
            .Replace("Ö", "Oe", StringComparison.Ordinal)
            .Replace("Ü", "Ue", StringComparison.Ordinal)
            .Replace("ä", "ae", StringComparison.Ordinal)
            .Replace("ö", "oe", StringComparison.Ordinal)
            .Replace("ü", "ue", StringComparison.Ordinal)
            .Replace("ß", "ss", StringComparison.Ordinal);
        var collapsed = value
            .Replace("Ae", "Ä", StringComparison.Ordinal)
            .Replace("Oe", "Ö", StringComparison.Ordinal)
            .Replace("Ue", "Ü", StringComparison.Ordinal)
            .Replace("ae", "ä", StringComparison.Ordinal)
            .Replace("oe", "ö", StringComparison.Ordinal)
            .Replace("ue", "ü", StringComparison.Ordinal)
            .Replace("ss", "ß", StringComparison.Ordinal);

        return $"{value} {expanded} {collapsed}";
    }

    private static string BuildTitleText(TrackRecord t)
        => ExpandGermanUmlautVariants(JoinTrimmed(t.Title, t.SortTitle));

    private static string BuildAlbumText(TrackRecord t)
        => ExpandGermanUmlautVariants(JoinTrimmed(t.Album, t.SortAlbum));

    private static string BuildArtistText(TrackRecord t)
        => ExpandGermanUmlautVariants(JoinTrimmed(t.Artist, t.SortArtist));

    private static string BuildAlbumArtistText(TrackRecord t)
        => ExpandGermanUmlautVariants(JoinTrimmed(t.AlbumArtist, t.SortAlbumArtist));

    private static string BuildAllText(TrackRecord t)
    {
        var values = new object?[]
        {
            t.Path, t.FileName, t.FileSize, t.ModifiedAt, t.AddedAt,
            t.Format, t.Duration, t.SampleRate, t.BitDepth, t.Channels, t.Bitrate,
            t.IsLossless, t.IsDsd, t.DsdRate, t.Title, t.SortTitle, t.Artist, t.SortArtist,
            t.AlbumArtist, t.SortAlbumArtist, t.Album, t.SortAlbum,
            MusicBrainzGenreMetadata.Combine(t.Genre, t.MusicBrainzGenres, t.MusicBrainzTags),
            t.Year, t.Date,
            t.TrackNumber, t.TrackTotal, t.DiscNumber, t.DiscTotal, t.Composer, t.Conductor,
            t.Lyricist, t.Lyrics, t.Comment, t.Copyright, t.Publisher, t.EncodedBy,
            t.EncodingSettings, t.Bpm, t.Compilation, t.Isrc, t.Language, t.Mood,
            t.ReplayGainTrack, t.ReplayGainAlbum, t.MusicBrainzTrackId, t.MusicBrainzReleaseId,
            t.MusicBrainzArtistId, t.AcoustIdFingerprint, t.HasCover, t.CoverMimeType
        };
        return ExpandGermanUmlautVariants(JoinTrimmed(values));
    }

    private static string JoinTrimmed(params object?[] values)
        => string.Join(
            ' ',
            values
                .Select(value => value?.ToString()?.Trim())
                .Where(value => !string.IsNullOrEmpty(value)));
}
