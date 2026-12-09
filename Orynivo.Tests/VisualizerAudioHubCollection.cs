using Xunit;

namespace Orynivo.Tests;

/// <summary>
/// Serializes tests that observe the process-wide visualizer audio hub so
/// another collection cannot push, clear or replace its analyzer concurrently.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class VisualizerAudioHubCollection
{
    /// <summary>Shared collection name.</summary>
    public const string Name = "Visualizer audio hub";
}
