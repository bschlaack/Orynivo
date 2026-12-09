using Orynivo.Library;
using Xunit;

namespace Orynivo.Core.Tests;

/// <summary>Verifies artist-page candidate scoring and rejection.</summary>
public sealed class ArtistProfileMatcherTests
{
    /// <summary>An exact title with music identity evidence scores highest.</summary>
    [Fact]
    public void ExactMusicPageScoresHighest()
    {
        var exact = ArtistProfileMatcher.Score(
            "Rush", "Rush", "kanadische Rockband", "Rush ist eine kanadische Rockband.", false, true);
        var disambiguated = ArtistProfileMatcher.Score(
            "Rush", "Rush (Band)", "kanadische Rockband", "Rush ist eine kanadische Rockband.", false, true);

        Assert.NotNull(exact);
        Assert.NotNull(disambiguated);
        Assert.True(exact > disambiguated);
    }

    /// <summary>Disambiguation, list and work pages are rejected.</summary>
    /// <param name="title">Candidate title.</param>
    /// <param name="description">Candidate description.</param>
    /// <param name="isDisambiguation">Whether the provider marks a disambiguation page.</param>
    [Theory]
    [InlineData("Air", "Wikimedia-Begriffsklärungsseite", false)]
    [InlineData("Air", "Wikimedia-Begriffsklärungsseite", true)]
    [InlineData("List of Boston band members", "Wikimedia list article", false)]
    [InlineData("Chicago (Album)", "Album von Chicago", false)]
    [InlineData("Kansas (Album)", "Album von Kansas", false)]
    [InlineData("Live 8", "Rockkonzert", false)]
    public void RejectsNonArtistPages(string title, string description, bool isDisambiguation)
    {
        var score = ArtistProfileMatcher.Score(
            title.Split(' ')[0], title, description,
            "Ein Text ohne Personenbezug.", isDisambiguation, true);
        Assert.Null(score);
    }

    /// <summary>Non-music people, places and works are rejected even when the title matches.</summary>
    [Fact]
    public void RejectsNonMusicEntities()
    {
        Assert.Null(ArtistProfileMatcher.Score(
            "Chicago", "Chicago", "bevölkerungsreichste Stadt des US-Bundesstaats Illinois",
            "Chicago ist eine Stadt am Südwestufer des Michigansees.", false, true));
        Assert.Null(ArtistProfileMatcher.Score(
            "Muse", "Muse (Mythologie)", "Göttinnen der griechischen Mythologie",
            "Die Musen sind in der griechischen Mythologie Schutzgöttinnen der Künste.", false, true));
    }

    /// <summary>A title that only contains the name in the middle is not the artist.</summary>
    [Fact]
    public void RejectsUnrelatedContainedName()
    {
        Assert.Null(ArtistProfileMatcher.Score(
            "Chicago", "Art Ensemble of Chicago", "US-amerikanische Band",
            "Das Art Ensemble of Chicago ist eine US-amerikanische Band.", false, true));
    }

    /// <summary>A missing leading article still matches an otherwise exact page.</summary>
    [Fact]
    public void ToleratesMissingLeadingArticle()
    {
        Assert.NotNull(ArtistProfileMatcher.Score(
            "Beatles", "The Beatles", "britische Rockband",
            "The Beatles waren eine britische Rockband.", false, true));
        Assert.NotNull(ArtistProfileMatcher.Score(
            "Ärzte", "Die Ärzte", "deutsche Punkrockband",
            "Die Ärzte sind eine deutsche Punkrockband.", false, true));
    }

    /// <summary>Germanic compounds such as "Poprockband" identify the artist.</summary>
    [Fact]
    public void RecognizesGermanCompoundMusicTerms()
    {
        Assert.NotNull(ArtistProfileMatcher.Score(
            "The Beatles", "The Beatles", "englische Poprockband",
            "The Beatles waren eine englische Poprockband.", false, true));
        Assert.NotNull(ArtistProfileMatcher.Score(
            "Metallica", "Metallica", "US-amerikanische Metalband",
            "Metallica ist eine US-amerikanische Metalband.", false, true));
    }

    /// <summary>The compound matcher does not treat "husband" as a music band.</summary>
    [Fact]
    public void DoesNotMatchHusbandAsBand()
    {
        Assert.Null(ArtistProfileMatcher.Score(
            "Hugh", "Hugh Jackman", "australischer Schauspieler, Ehemann von",
            "Hugh Jackman is an Australian actor and husband of an actress.", false, true));
    }

    /// <summary>A documented stage name resolves the artist's civil-name page.</summary>
    [Fact]
    public void ResolvesStageNameFromBiography()
    {
        Assert.NotNull(ArtistProfileMatcher.Score(
            "Blümchen",
            "Jasmin Wagner",
            "deutsche Schauspielerin, Popsängerin und Moderatorin",
            "Jasmin Schütz (geborene Wagner, geschiedene Sippel; * 20. April 1980 in Hamburg) " +
            "ist eine deutsch-kroatische Schauspielerin, Pop-Sängerin und Moderatorin. Sie wurde " +
            "mit deutschsprachigen Liedern unter dem Künstlernamen Blümchen bekannt.",
            false,
            true));
    }

    /// <summary>A song article that mentions the stage name is still not the artist.</summary>
    [Fact]
    public void RejectsSongPageThatMentionsStageName()
    {
        Assert.Null(ArtistProfileMatcher.Score(
            "Blümchen",
            "Herz an Herz",
            "Liebeslied der deutschen Band Paso Doble aus dem Jahr 1985",
            "Herz an Herz ist ein Liebeslied der deutschen Band Paso Doble aus dem Jahr 1985. " +
            "Ein Erfolg wurde 1995 auch die Eurodance-Version von Blümchen.",
            false,
            true));
    }

    /// <summary>An unlabelled mention of the name in another musician's biography is not an alias.</summary>
    [Fact]
    public void RejectsUnlabelledMentionInOtherBiography()
    {
        Assert.Null(ArtistProfileMatcher.Score(
            "Blümchen",
            "Frank Hieber",
            "deutscher Musiker",
            "Frank Hieber ist ein deutscher Musiker. Er schrieb den Titel für Blümchen.",
            false,
            true));
    }

    /// <summary>Music disambiguators identify the artist even without a description.</summary>
    [Fact]
    public void AcceptsMusicDisambiguator()
    {
        Assert.NotNull(ArtistProfileMatcher.Score(
            "Air", "Air (französische Band)", null,
            "Air ist ein französisches Electronica-Duo.", false, false));
    }

    /// <summary>The first extract sentence is used when the provider omits a description.</summary>
    [Fact]
    public void FallsBackToExtractSentence()
    {
        Assert.NotNull(ArtistProfileMatcher.Score(
            "Muse", "Muse (Band)", null,
            "Muse ist eine britische Rockband, die 1994 gegründet wurde.", false, false));
        Assert.Null(ArtistProfileMatcher.Score(
            "Muse", "Muse (Mythologie)", null,
            "Die Musen sind Schutzgöttinnen der Künste.", false, false));
    }

    /// <summary>Russian, Chinese and Hindi descriptions identify musical artists.</summary>
    /// <param name="description">Localized description.</param>
    [Theory]
    [InlineData("российская группа")]
    [InlineData("中国乐队")]
    [InlineData("भारतीय बैंड")]
    public void RecognizesLocalizedMusicTerms(string description)
    {
        Assert.NotNull(ArtistProfileMatcher.Score(
            "Кино", "Кино (группа)", description, description, false, false));
    }

    /// <summary>A music page with the expected prefix outranks an unrelated music person.</summary>
    [Fact]
    public void PrefersArtistPrefixOverSimilarPerson()
    {
        var artist = ArtistProfileMatcher.Score(
            "Queen", "Queen (Band)", "britische Rockband", "Queen ist eine britische Rockband.", false, true);
        var person = ArtistProfileMatcher.Score(
            "Queen", "Queen Jane (Musikerin)", "britische Musikerin", "Queen Jane ist eine Musikerin.", false, true);

        Assert.NotNull(artist);
        Assert.NotNull(person);
        Assert.True(artist > person);
    }

    /// <summary>The exact-title fallback rejects a different band whose name only starts with the artist.</summary>
    [Fact]
    public void MinimumTierRejectsPrefixOnlyBand()
    {
        Assert.Null(ArtistProfileMatcher.Score(
            "Live", "Live Report", "britische Band",
            "Live Report ist eine britische Band.", false, true, minimumTitleTier: 3));
        Assert.NotNull(ArtistProfileMatcher.Score(
            "America", "America (Band)", "britisch-US-amerikanische Rockband",
            "America ist eine britisch-US-amerikanische Rockband.", false, true, minimumTitleTier: 3));
    }
}
