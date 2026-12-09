using System.Text;
using System.Text.RegularExpressions;

namespace Orynivo.Library;

/// <summary>
/// Selects the best Wikipedia search candidate for an artist profile. The matcher
/// prefers an exact or artist-disambiguated title and rejects lists, disambiguation
/// pages, works, places and other non-music articles before a biography is used.
/// </summary>
internal static class ArtistProfileMatcher
{
    /// <summary>Latin-script terms that identify a musical person, group or ensemble.</summary>
    private static readonly string[] LatinMusicIdentityTerms =
    [
        "band", "group", "duo", "trio", "ensemble", "orchestra", "choir", "chorale",
        "musician", "singer", "vocalist", "rapper", "composer", "songwriter",
        "lyricist", "producer", "record producer", "dj", "disc jockey", "conductor",
        "guitarist", "drummer", "bassist", "keyboardist", "pianist", "saxophonist",
        "trumpeter", "violinist", "cellist", "organist", "percussionist", "flutist",
        "recording artist", "supergroup", "boy band", "girl group", "rock band",
        "pop band", "jazz band", "punk band", "musical artist", "music project",
        "bandleader", "band member", "multi-instrumentalist", "instrumentalist",
        "frontman", "frontwoman", "arranger", "arrangeur", "kapellmeister",
        "kantor", "tribute band", "cover band",
        "musiker", "musikerin", "musikant", "sänger", "sängerin", "rapperin",
        "komponist", "komponistin", "produzent", "musikproduzent",
        "hitproduzent", "dirigent", "dirigentin", "gitarrist", "gitarristin",
        "schlagzeuger", "schlagzeugerin", "bassist", "bassistin", "keyboarder",
        "pianist", "pianistin", "saxophonist", "trompeter", "geiger", "cellist",
        "organist", "perkussionist", "flötist", "liedermacher", "liedtexter",
        "musikgruppe", "musikprojekt", "musikduo", "musiktrio", "musikquartett",
        "musikensemble", "boygroup", "girlgroup", "rockband", "popband",
        "jazzband", "punkband", "punkrockband", "hardrockband", "metalband",
        "bluesband", "countryband", "folkband", "indieband", "synthband",
        "liveband", "schulband", "coverband", "tributeband", "bigband",
        "swingband", "orchester", "chor", "sinfonieorchester",
        "symphonieorchester", "kammerorchester", "jugendorchester",
        "blasorchester", "streichorchester", "opernorchester", "opernsänger",
        "popsänger", "rocksänger", "jazzsänger", "bluessänger", "musicalsänger",
        "kammersänger", "männerchor", "frauenchor", "kinderchor", "kammerchor",
        "kirchenchor", "jazzchor", "musicalchor", "chorleiter",
        "studiomusiker", "sessionmusiker", "filmkomponist", "opernkomponist",
        "musicalkomponist", "interpret", "künstler", "musicien", "musicienne",
        "chanteur", "chanteuse", "rappeur", "rappeuse", "compositeur",
        "compositrice", "producteur", "productrice", "guitariste", "batteur",
        "bassiste", "pianiste", "chef d'orchestre", "chef d’orchestre",
        "chorale", "auteur-compositeur", "músico", "cantante", "rapero",
        "rapera", "compositor", "compositora", "productor", "productora",
        "guitarrista", "baterista", "bajista", "pianista",
        "director de orquesta", "orquesta", "coro", "dúo", "trío", "conjunto",
        "grupo", "bands", "groups", "musicians", "singers", "producers",
        "composers", "rappers", "songwriters", "duos", "trios"
    ];

    /// <summary>Germanic compound suffixes that identify a musical person or group.</summary>
    private static readonly string[] CompoundMusicSuffixes =
    [
        "band", "musiker", "musikerin", "sänger", "sängerin", "komponist",
        "komponistin", "produzent", "produzenten", "dirigent", "dirigentin",
        "dirigenten", "gitarrist", "gitarristin", "gitarristen", "schlagzeuger",
        "schlagzeugerin", "bassist", "bassistin", "bassisten", "pianist",
        "pianistin", "pianisten", "orchester", "chor", "gruppe", "duo", "trio",
        "rapper", "rapperin", "liedermacher", "liedtexter", "interpret",
        "interpreten", "künstler", "künstlerin", "musikant", "chorleiter"
    ];

    /// <summary>Work and media descriptions that must not stand in for an artist page.</summary>
    private static readonly string[] WorkDescriptionSuffixes =
    [
        "album", "lied", "song", "single", "film", "serie", "buch", "hörspiel",
        "hörbuch", "computerspiel", "videospiel", "trickfilm", "soundtrack",
        "dokumentation", "canción", "chanson", "série", "livre", "libro",
        "película", "pelicula"
    ];

    /// <summary>Non-Latin work terms that must not stand in for an artist page.</summary>
    private static readonly string[] NonLatinWorkTerms =
    [
        "альбом", "песня", "фильм", "сериал", "книга", "专辑", "專輯", "歌曲",
        "电影", "電影", "系列", "书", "書", "एल्बम", "गीत", "फ़िल्म", "फिल्म",
        "श्रृंखला", "पुस्तक"
    ];

    /// <summary>Phrases that identify the requested name as the page subject's stage name.</summary>
    private static readonly string[] AliasMarkers =
    [
        "künstlername", "künstlernamen", "pseudonym", "stage name", "alias",
        "bekannt als", "known as", "known professionally as", "better known as",
        "unter dem namen", "unter dem künstlernamen", "firmiert als", "trat als"
    ];

    /// <summary>Non-Latin terms that identify a musical person, group or ensemble.</summary>
    private static readonly string[] NonLatinMusicIdentityTerms =
    [
        "группа", "музыкант", "певец", "певица", "рэпер", "рэперша", "композитор",
        "продюсер", "диджей", "гитарист", "барабанщик", "басист", "пианист",
        "дирижёр", "дирижер", "оркестр", "хор", "ансамбль", "дуэт", "трио",
        "исполнитель", "исполнительница", "乐队", "樂隊", "乐团", "樂團", "音乐家",
        "音樂家", "歌手", "男歌手", "女歌手", "说唱歌手", "說唱歌手", "作曲家",
        "音乐制作人", "音樂製作人", "制作人", "製作人", "吉他手", "鼓手",
        "贝斯手", "貝斯手", "钢琴家", "鋼琴家", "指挥家", "指揮家", "管弦乐团",
        "管弦樂團", "合唱团", "合唱團", "组合", "組合", "二人组", "三人组",
        "संगीतकार", "संगीतज्ञ", "गायक", "गायिका", "गीतकार", "संगीत निर्देशक",
        "संगीत निर्माता", "रैपर", "बैंड", "संगीत समूह", "संगीत मंडली", "वादक",
        "गिटारवादक", "ड्रमर", "पियानोवादक", "गायन"
    ];

    /// <summary>Leading articles whose omission must not hide an otherwise exact artist page.</summary>
    private static readonly string[] LeadingArticles =
    [
        "the", "a", "an", "die", "der", "das", "les", "le", "la", "los", "las", "el", "l'"
    ];

    /// <summary>Work and media suffixes that never identify the artist itself.</summary>
    private static readonly string[] RejectedTitleSuffixes =
    [
        "album", "ep", "single", "song", "lied", "film", "series", "serie",
        "video game", "computerspiel", "book", "buch", "tour", "tournee",
        "konzert", "concert", "festival", "award", "preis"
    ];

    /// <summary>Latin music terms compiled as whole-word matches.</summary>
    private static readonly Regex LatinMusicIdentityRegex = CreateLatinRegex(LatinMusicIdentityTerms);

    /// <summary>Germanic compound suffixes compiled for compound-word matches.</summary>
    private static readonly Regex LatinMusicCompoundRegex = CreateCompoundRegex(CompoundMusicSuffixes);

    /// <summary>Work-description suffixes compiled for compound-word matches.</summary>
    private static readonly Regex WorkDescriptionRegex =
        CreateCompoundRegex(WorkDescriptionSuffixes, excludeHusbandBand: false);

    /// <summary>Word-separator normalizer.</summary>
    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.CultureInvariant);

    /// <summary>Parenthesized title suffix matcher.</summary>
    private static readonly Regex ParenthesizedSuffixRegex = new(
        @"\(([^()]*)\)\s*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Scores one Wikipedia candidate for the requested artist name.
    /// </summary>
    /// <param name="artistName">Artist name or explicit lookup query.</param>
    /// <param name="title">Candidate page title.</param>
    /// <param name="description">Short Wikipedia description, when supplied.</param>
    /// <param name="extract">Candidate intro extract.</param>
    /// <param name="isDisambiguation">Whether the page is marked as a disambiguation page.</param>
    /// <param name="hasImage">Whether the candidate supplies a page image.</param>
    /// <param name="minimumTitleTier">Minimum accepted title relation; three requires an exact or disambiguated title.</param>
    /// <returns>The candidate score, or <see langword="null"/> when it must be rejected.</returns>
    internal static int? Score(
        string artistName,
        string title,
        string? description,
        string? extract,
        bool isDisambiguation,
        bool hasImage,
        int minimumTitleTier = 1)
    {
        if (string.IsNullOrWhiteSpace(artistName) || string.IsNullOrWhiteSpace(title))
            return null;
        if (isDisambiguation || IsRejectedPage(title, description))
            return null;

        var name = Normalize(artistName);
        var candidateTitle = Normalize(title);
        var titleTier = GetTitleTier(name, candidateTitle);
        if (titleTier == 0)
        {
            // A stage name may be documented in the first biography lines while the page
            // title is the artist's civil name (for example "Blümchen" and "Jasmin Wagner").
            if (!HasAliasEvidence(extract, name))
                return null;
            titleTier = 3;
        }
        else if (titleTier < minimumTitleTier)
        {
            return null;
        }

        if (!IsMusicIdentity(title, description, extract))
            return null;
        return titleTier * 2 + (hasImage ? 1 : 0);
    }

    /// <summary>Rejects list, disambiguation, work and place pages before their text is inspected.</summary>
    /// <param name="title">Candidate page title.</param>
    /// <param name="description">Short Wikipedia description, when supplied.</param>
    /// <returns><see langword="true"/> when the page cannot identify the artist.</returns>
    internal static bool IsRejectedPage(string title, string? description)
    {
        var normalizedTitle = Normalize(title);
        if (normalizedTitle.StartsWith("list of ", StringComparison.Ordinal) ||
            normalizedTitle.StartsWith("lists of ", StringComparison.Ordinal) ||
            normalizedTitle.StartsWith("liste ", StringComparison.Ordinal) ||
            normalizedTitle.StartsWith("index of ", StringComparison.Ordinal) ||
            normalizedTitle.StartsWith("outline of ", StringComparison.Ordinal) ||
            normalizedTitle.StartsWith("category:", StringComparison.Ordinal) ||
            normalizedTitle.StartsWith("kategorie:", StringComparison.Ordinal))
        {
            return true;
        }

        var normalizedDescription = Normalize(description ?? string.Empty);
        if (normalizedDescription.Contains("begriffsklärung", StringComparison.Ordinal) ||
            normalizedDescription.Contains("disambiguation", StringComparison.Ordinal) ||
            normalizedDescription.Contains("wikimedia list", StringComparison.Ordinal) ||
            normalizedDescription.Contains("wikimedia liste", StringComparison.Ordinal) ||
            normalizedDescription.Contains("list article", StringComparison.Ordinal) ||
            normalizedDescription.Contains("liste von", StringComparison.Ordinal) ||
            normalizedDescription.StartsWith("list of ", StringComparison.Ordinal) ||
            normalizedDescription.StartsWith("lists of ", StringComparison.Ordinal))
        {
            return true;
        }

        // A work description such as "Liebeslied der deutschen Band ..." must not stand in
        // for an artist page even when it mentions the artist later.
        var earliestWork = MinIndex(
            FirstLatinMatchIndex(normalizedDescription, WorkDescriptionRegex),
            FirstTermIndex(normalizedDescription, NonLatinWorkTerms));
        var earliestMusic = MinIndex(
            FirstLatinMatchIndex(normalizedDescription, LatinMusicIdentityRegex),
            FirstTermIndex(normalizedDescription, NonLatinMusicIdentityTerms));
        if (earliestWork >= 0 && (earliestMusic < 0 || earliestWork < earliestMusic))
            return true;

        var suffix = ParenthesizedSuffixRegex.Match(normalizedTitle);
        if (suffix.Success)
        {
            var disambiguator = suffix.Groups[1].Value.Trim();
            if (RejectedTitleSuffixes.Contains(disambiguator, StringComparer.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>Determines whether a candidate describes a musical person, group or ensemble.</summary>
    /// <param name="title">Candidate page title.</param>
    /// <param name="description">Short Wikipedia description, when supplied.</param>
    /// <param name="extract">Candidate intro extract.</param>
    /// <returns><see langword="true"/> when music identity evidence is present.</returns>
    internal static bool IsMusicIdentity(string title, string? description, string? extract)
    {
        var suffix = ParenthesizedSuffixRegex.Match(title);
        if (suffix.Success)
        {
            var disambiguator = suffix.Groups[1].Value;
            if (LatinMusicIdentityRegex.IsMatch(disambiguator) ||
                LatinMusicCompoundRegex.IsMatch(disambiguator) ||
                NonLatinMusicIdentityTerms.Any(term =>
                    disambiguator.Contains(term, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(description))
        {
            return LatinMusicIdentityRegex.IsMatch(description) ||
                   LatinMusicCompoundRegex.IsMatch(description) ||
                   NonLatinMusicIdentityTerms.Any(term =>
                       description.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var evidence = FirstSentence(extract);
        if (evidence.Length == 0)
            return false;
        if (LatinMusicIdentityRegex.IsMatch(evidence) ||
            LatinMusicCompoundRegex.IsMatch(evidence))
        {
            return true;
        }
        foreach (var term in NonLatinMusicIdentityTerms)
        {
            if (evidence.Contains(term, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>Finds a stage-name or alias statement near the requested name in the biography.</summary>
    /// <param name="extract">Candidate intro extract.</param>
    /// <param name="name">Normalized artist or stage name.</param>
    /// <returns><see langword="true"/> when the name is introduced as an alias of the subject.</returns>
    private static bool HasAliasEvidence(string? extract, string name)
    {
        if (string.IsNullOrWhiteSpace(extract))
            return false;

        var bounded = extract.Length > 500 ? extract[..500] : extract;
        var text = Normalize(bounded);
        var index = text.IndexOf(name, StringComparison.Ordinal);
        while (index >= 0)
        {
            if (IsWholeWord(text, index, name.Length))
            {
                var start = Math.Max(0, index - 90);
                var end = Math.Min(text.Length, index + name.Length + 50);
                var window = text[start..end];
                if (AliasMarkers.Any(marker =>
                        window.Contains(marker, StringComparison.Ordinal)))
                {
                    return true;
                }
            }

            index = text.IndexOf(name, index + 1, StringComparison.Ordinal);
        }

        return false;
    }

    /// <summary>Checks whether a match is delimited by non-letter or non-digit characters.</summary>
    /// <param name="text">Searched text.</param>
    /// <param name="index">Match start.</param>
    /// <param name="length">Match length.</param>
    /// <returns><see langword="true"/> for a whole-word match.</returns>
    private static bool IsWholeWord(string text, int index, int length)
    {
        var before = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
        var afterIndex = index + length;
        var after = afterIndex >= text.Length || !char.IsLetterOrDigit(text[afterIndex]);
        return before && after;
    }

    /// <summary>Returns the first match index of a regular expression.</summary>
    /// <param name="text">Searched text.</param>
    /// <param name="regex">Expression to match.</param>
    /// <returns>The match index, or <c>-1</c>.</returns>
    private static int FirstLatinMatchIndex(string text, Regex regex)
    {
        var match = regex.Match(text);
        return match.Success ? match.Index : -1;
    }

    /// <summary>Returns the first occurrence of any supplied term.</summary>
    /// <param name="text">Searched text.</param>
    /// <param name="terms">Terms to search.</param>
    /// <returns>The earliest index, or <c>-1</c>.</returns>
    private static int FirstTermIndex(string text, IEnumerable<string> terms)
    {
        var earliest = -1;
        foreach (var term in terms)
        {
            var index = text.IndexOf(term, StringComparison.Ordinal);
            if (index >= 0 && (earliest < 0 || index < earliest))
                earliest = index;
        }

        return earliest;
    }

    /// <summary>Returns the smaller non-negative index.</summary>
    /// <param name="left">First index.</param>
    /// <param name="right">Second index.</param>
    /// <returns>The smaller non-negative index, or <c>-1</c>.</returns>
    private static int MinIndex(int left, int right) =>
        left < 0 ? right : right < 0 ? left : Math.Min(left, right);

    /// <summary>Normalizes a name or title for ordinal comparison.</summary>
    /// <param name="value">Raw title, description or lookup name.</param>
    /// <returns>Lower-case, whitespace-collapsed text.</returns>
    private static string Normalize(string value) =>
        WhitespaceRegex.Replace(value.Normalize(NormalizationForm.FormKC).Trim(), " ").ToLowerInvariant();

    /// <summary>Ranks a title by its relation to the requested artist name.</summary>
    /// <param name="name">Normalized artist name.</param>
    /// <param name="title">Normalized candidate title.</param>
    /// <returns>Five for an exact match down to one for an article-qualified prefix, or zero.</returns>
    private static int GetTitleTier(string name, string title)
    {
        if (title == name)
            return 5;
        if (title.StartsWith(name + " (", StringComparison.Ordinal))
            return 3;
        if (title.StartsWith(name + " ", StringComparison.Ordinal))
            return 2;

        var strippedName = StripLeadingArticle(name);
        var strippedTitle = StripLeadingArticle(title);
        if (strippedTitle == strippedName)
            return 4;
        if (strippedTitle.StartsWith(strippedName + " (", StringComparison.Ordinal))
            return 2;
        if (strippedTitle.StartsWith(strippedName + " ", StringComparison.Ordinal))
            return 1;
        return 0;
    }

    /// <summary>Removes one leading localized article for comparison.</summary>
    /// <param name="value">Normalized name or title.</param>
    /// <returns>The value without its leading article.</returns>
    private static string StripLeadingArticle(string value)
    {
        foreach (var article in LeadingArticles)
        {
            if (article.EndsWith('\''))
            {
                if (value.StartsWith(article, StringComparison.Ordinal) && value.Length > article.Length)
                    return value[article.Length..];
                continue;
            }

            if (value.StartsWith(article + " ", StringComparison.Ordinal) && value.Length > article.Length + 1)
                return value[(article.Length + 1)..];
        }

        return value;
    }

    /// <summary>Returns the first sentence of an extract, bounded for matching.</summary>
    /// <param name="extract">Candidate extract.</param>
    /// <returns>The first sentence or an empty string.</returns>
    private static string FirstSentence(string? extract)
    {
        if (string.IsNullOrWhiteSpace(extract))
            return string.Empty;
        var bounded = extract.Length > 400 ? extract[..400] : extract;
        var end = bounded.IndexOfAny(['.', '!', '?', '\n']);
        return end >= 0 ? bounded[..end] : bounded;
    }

    /// <summary>Builds a whole-word matcher for Latin-script terms.</summary>
    /// <param name="terms">Terms to match.</param>
    /// <returns>The compiled matcher.</returns>
    private static Regex CreateLatinRegex(IEnumerable<string> terms)
    {
        var pattern = string.Join('|', terms.Select(Regex.Escape));
        return new Regex(
            $@"(?<![\p{{L}}\p{{N}}])(?:{pattern})(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>Builds a matcher for Germanic compound words ending in a music suffix.</summary>
    /// <param name="suffixes">Music suffixes to match at the end of a word.</param>
    /// <param name="excludeHusbandBand">Whether to exclude the English word "husband" from the band suffix.</param>
    /// <returns>The compiled matcher.</returns>
    private static Regex CreateCompoundRegex(IEnumerable<string> suffixes, bool excludeHusbandBand = true)
    {
        var pattern = string.Join('|', suffixes.Select(suffix =>
            excludeHusbandBand && suffix == "band"
                ? @"[\p{L}]*(?<!hus)band"
                : $@"[\p{{L}}]*{Regex.Escape(suffix)}"));
        return new Regex(
            $@"(?<![\p{{L}}\p{{N}}])(?:{pattern})(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
