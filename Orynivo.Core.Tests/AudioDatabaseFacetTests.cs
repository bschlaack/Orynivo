using Orynivo.Library;
using Xunit;

namespace Orynivo.Core.Tests;

/// <summary>Verifies bounded reads of local track facets.</summary>
public sealed class AudioDatabaseFacetTests
{
    /// <summary>Only requested existing tracks are returned with the ordinary facet values.</summary>
    [Fact]
    public void GetTrackFacetsByIds_RestrictsRowsAcrossBatches()
    {
        var root = Path.Combine(Path.GetTempPath(), $"orynivo-facets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var databasePath = Path.Combine(root, "library.db");
        var previousProfile = AudioDatabase.ActiveProfileId;
        try
        {
            using var database = new AudioDatabase(databasePath);
            AudioDatabase.SetActiveProfile("facet-test");
            foreach (var title in new[] { "First", "Second", "Other" })
            {
                var path = Path.Combine(root, $"{title}.flac");
                database.Upsert(new TrackRecord
                {
                    Path = path,
                    SourcePath = path,
                    FileName = Path.GetFileName(path),
                    ModifiedAt = 1,
                    AddedAt = 1,
                    Title = title,
                    Genre = "Jazz",
                    Format = "FLAC",
                    Bitrate = 900
                });
            }

            var tracks = database.GetTrackListPage(0, 3).ToDictionary(track => track.Title!);
            var first = tracks["First"].Id;
            var second = tracks["Second"].Id;
            var other = tracks["Other"].Id;
            database.SetTrackFavorite(second, true);
            database.SetTrackUserRating(second, 4);

            var candidates = new[] { first }
                .Concat(Enumerable.Range(1, 499).Select(id => -(long)id))
                .Concat([second, first]);
            var expected = database.GetTrackFacets()
                .Where(facet => facet.Id != other)
                .OrderBy(facet => facet.Id)
                .ToArray();

            Assert.Empty(database.GetTrackFacetsByIds([]));
            var actual = database.GetTrackFacetsByIds(candidates).OrderBy(facet => facet.Id).ToArray();
            Assert.Equal(expected, actual);
            Assert.Contains(actual, facet => facet.Id == second && facet.IsFavorite && facet.UserRating == 4);
        }
        finally
        {
            AudioDatabase.SetActiveProfile(previousProfile);
            CoreTestDatabase.ClearPool(databasePath);
            Directory.Delete(root, recursive: true);
        }
    }
}
