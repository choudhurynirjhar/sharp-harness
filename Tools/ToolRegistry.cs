using System.Text.Json;
using AgentHarness.Ollama;
using AgentHarness.Skills;

namespace AgentHarness.Tools;

public sealed class ToolRegistry
{
    private readonly Dictionary<string, IAgentTool> _toolsByName;
    private readonly HashSet<string> _activeSkillNames = new(StringComparer.Ordinal);

    public ToolRegistry(IEnumerable<IAgentTool> globalTools, SkillCatalog skillCatalog)
    {
        _toolsByName = globalTools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);

        foreach (var skillTool in skillCatalog.Skills.SelectMany(skill => skill.CustomTools))
        {
            _toolsByName[skillTool.Name] = skillTool;
        }

        var activateSkillTool = new ActivateSkillTool(skillCatalog, this);
        _toolsByName[activateSkillTool.Name] = activateSkillTool;
    }

    public IReadOnlySet<string> ActiveSkillNames => _activeSkillNames;

    public void ActivateSkill(string skillName)
    {
        _activeSkillNames.Add(skillName);
    }

    public IReadOnlyList<OllamaToolDefinition> GetToolDefinitions()
    {
        var tools = new List<OllamaToolDefinition>();

        foreach (var tool in _toolsByName.Values)
        {
            if (tool is ExternalProcessTool skillTool)
            {
                if (!_activeSkillNames.Contains(skillTool.SkillName))
                {
                    continue;
                }
            }

            tools.Add(new OllamaToolDefinition(tool.Name, tool.Description, tool.ParametersSchema));
        }

        return tools;
    }

    public async Task<string> InvokeAsync(string toolName, JsonElement arguments, CancellationToken cancellationToken)
    {
        if (!_toolsByName.TryGetValue(toolName, out var tool))
        {
            throw new InvalidOperationException($"Model requested unknown tool '{toolName}'.");
        }

        if (tool is ExternalProcessTool skillTool && !_activeSkillNames.Contains(skillTool.SkillName))
        {
            throw new InvalidOperationException(
                $"Skill tool '{toolName}' is not available until skill '{skillTool.SkillName}' is activated.");
        }

        return await tool.InvokeAsync(arguments, cancellationToken);
    }
}
