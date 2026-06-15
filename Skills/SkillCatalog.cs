using System.Text.Json;
using AgentHarness.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentHarness.Skills;

public sealed class SkillCatalog
{
    public const string SkillsDirectoryName = ".skills";
    public const string SkillFileName = "SKILL.md";

    private readonly string _skillsRoot;
    private readonly ILogger<SkillCatalog> _logger;
    private readonly List<SkillDefinition> _skills = [];

    public SkillCatalog(string? workingDirectory = null, ILogger<SkillCatalog>? logger = null)
    {
        var root = workingDirectory ?? Directory.GetCurrentDirectory();
        _skillsRoot = Path.Combine(root, SkillsDirectoryName);
        _logger = logger ?? NullLogger<SkillCatalog>.Instance;
        Load();
    }

    public string SkillsRoot => _skillsRoot;

    public IReadOnlyList<SkillDefinition> Skills => _skills;

    public SkillDefinition? GetSkill(string skillName) =>
        _skills.FirstOrDefault(skill => string.Equals(skill.Name, skillName, StringComparison.Ordinal));

    public string BuildCatalogSystemMessage()
    {
        if (_skills.Count == 0)
        {
            return string.Empty;
        }

        var builder = new System.Text.StringBuilder();
        builder.AppendLine("Available skills:");
        builder.AppendLine();
        builder.AppendLine(
            "When a user request matches a skill, call activate_skill with that skill name before following the skill workflow.");
        builder.AppendLine();

        foreach (var skill in _skills)
        {
            builder.AppendLine($"- {skill.Name}: {skill.Description}");
            if (skill.BuiltinToolNames.Count > 0)
            {
                builder.AppendLine($"  Built-in tools: {string.Join(", ", skill.BuiltinToolNames)}");
            }

            if (skill.CustomTools.Count > 0)
            {
                var customToolNames = string.Join(", ", skill.CustomTools.Select(tool => tool.Name));
                builder.AppendLine($"  Custom tools (available after activation): {customToolNames}");
            }

            builder.AppendLine();
        }

        return builder.ToString().TrimEnd();
    }

    private void Load()
    {
        _skills.Clear();

        if (!Directory.Exists(_skillsRoot))
        {
            _logger.LogInformation("Skills directory not found at {SkillsRoot}.", _skillsRoot);
            return;
        }

        foreach (var skillDirectory in Directory.EnumerateDirectories(_skillsRoot))
        {
            var skillFilePath = Path.Combine(skillDirectory, SkillFileName);
            if (!File.Exists(skillFilePath))
            {
                _logger.LogWarning("Skipping skill directory without SKILL.md: {SkillDirectory}", skillDirectory);
                continue;
            }

            try
            {
                var content = File.ReadAllText(skillFilePath);
                var (frontmatter, instructions) = SkillFrontmatterParser.Parse(content);
                var customTools = LoadCustomToolsForSkill(skillDirectory, frontmatter.Name);

                _skills.Add(new SkillDefinition
                {
                    Name = frontmatter.Name,
                    Description = frontmatter.Description,
                    Instructions = instructions,
                    DirectoryPath = skillDirectory,
                    SkillFilePath = skillFilePath,
                    BuiltinToolNames = frontmatter.BuiltinToolNames,
                    CustomTools = customTools
                });

                _logger.LogInformation(
                    "Loaded skill {SkillName} with {CustomToolCount} custom tool(s).",
                    frontmatter.Name,
                    customTools.Count);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "Failed to load skill from {SkillFilePath}.",
                    skillFilePath);
            }
        }
    }

    private static List<ExternalProcessTool> LoadCustomToolsForSkill(string skillDirectory, string skillName)
    {
        var toolsDirectory = Path.Combine(skillDirectory, "tools");
        if (!Directory.Exists(toolsDirectory))
        {
            return [];
        }

        var customTools = new List<ExternalProcessTool>();

        foreach (var manifestPath in Directory.EnumerateFiles(toolsDirectory, "*.tool.json"))
        {
            var manifestJson = File.ReadAllText(manifestPath);
            var manifest = JsonSerializer.Deserialize<SkillToolManifest>(
                manifestJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (manifest is null)
            {
                throw new FormatException($"Could not parse tool manifest at '{manifestPath}'.");
            }

            manifest = new SkillToolManifest
            {
                Name = manifest.Name,
                Description = manifest.Description,
                Runtime = manifest.Runtime,
                Entry = manifest.Entry,
                Parameters = manifest.Parameters,
                ManifestPath = manifestPath
            };

            var entryPath = Path.IsPathRooted(manifest.Entry)
                ? manifest.Entry
                : Path.Combine(toolsDirectory, manifest.Entry);

            customTools.Add(new ExternalProcessTool(
                skillName,
                manifest,
                entryPath,
                skillDirectory));
        }

        return customTools;
    }
}
