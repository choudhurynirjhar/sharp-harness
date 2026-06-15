using AgentHarness.Tools;

namespace AgentHarness.Skills;

public sealed class SkillDefinition
{
    public required string Name { get; init; }

    public required string Description { get; init; }

    public required string Instructions { get; init; }

    public required string DirectoryPath { get; init; }

    public required string SkillFilePath { get; init; }

    public IReadOnlyList<string> BuiltinToolNames { get; init; } = [];

    public IReadOnlyList<ExternalProcessTool> CustomTools { get; init; } = [];
}
