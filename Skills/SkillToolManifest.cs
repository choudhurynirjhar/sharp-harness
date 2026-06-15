using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentHarness.Skills;

public sealed class SkillToolManifest
{
    public required string Name { get; init; }

    public required string Description { get; init; }

    public required string Runtime { get; init; }

    public required string Entry { get; init; }

    public required JsonElement Parameters { get; init; }

    [JsonIgnore]
    public string ManifestPath { get; init; } = string.Empty;
}
