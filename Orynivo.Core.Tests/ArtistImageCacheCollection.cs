using Xunit;

namespace Orynivo.Core.Tests;

/// <summary>
/// Serializes tests that observe the process-wide artist-image mutation gate so
/// cache ownership assertions cannot race another test's staging work.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ArtistImageCacheCollection
{
    /// <summary>Shared collection name.</summary>
    public const string Name = "Artist image cache";
}
