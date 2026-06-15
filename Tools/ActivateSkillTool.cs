using System.Text.Json;
using AgentHarness.Skills;

namespace AgentHarness.Tools;

public sealed class ActivateSkillTool : IAgentTool
{
    private static readonly JsonElement Schema = JsonSerializer.Deserialize<JsonElement>(
        """
        {
          "type": "object",
          "required": ["skill_name"],
          "properties": {
            "skill_name": {
              "type": "string",
              "description": "The name of the skill to activate."
            }
          }
        }
        """);

    private readonly SkillCatalog _skillCatalog;
    private readonly ToolRegistry _toolRegistry;

    public ActivateSkillTool(SkillCatalog skillCatalog, ToolRegistry toolRegistry)
    {
        _skillCatalog = skillCatalog;
        _toolRegistry = toolRegistry;
    }

    public string Name => "activate_skill";

    public string Description =>
        "Activates a skill by name and returns its instructions. Call this before following a skill workflow.";

    public JsonElement ParametersSchema => Schema;

    public Task<string> InvokeAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetProperty("skill_name", out var skillNameElement) ||
            skillNameElement.ValueKind != JsonValueKind.String)
        {
            throw new ArgumentException("Missing required argument 'skill_name'.");
        }

        var skillName = skillNameElement.GetString()?.Trim();
        if (string.IsNullOrWhiteSpace(skillName))
        {
            throw new ArgumentException("Argument 'skill_name' must not be empty.");
        }

        var skill = _skillCatalog.GetSkill(skillName);
        if (skill is null)
        {
            var availableSkills = string.Join(", ", _skillCatalog.Skills.Select(s => s.Name));
            throw new ArgumentException(
                $"Unknown skill '{skillName}'. Available skills: {availableSkills}.");
        }

        _toolRegistry.ActivateSkill(skill.Name);

        var customToolNames = skill.CustomTools.Select(tool => tool.Name).ToList();
        var result = new
        {
            skill_name = skill.Name,
            description = skill.Description,
            builtin_tools = skill.BuiltinToolNames,
            custom_tools = customToolNames,
            instructions = skill.Instructions
        };

        return Task.FromResult(JsonSerializer.Serialize(result));
    }
}
