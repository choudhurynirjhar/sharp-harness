using AgentHarness.Ollama;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentHarness.Skills;

public sealed class SkillSelector
{
    private const string RouterSystemPrompt =
        """
        You are a skill router. Choose the best matching skill for the user's request.
        Reply with ONLY the skill name, or "none". Do not explain.
        """;

    private readonly OllamaChatService _ollamaChatService;
    private readonly SkillCatalog _skillCatalog;
    private readonly ILogger<SkillSelector> _logger;

    public SkillSelector(
        OllamaChatService ollamaChatService,
        SkillCatalog skillCatalog,
        ILogger<SkillSelector>? logger = null)
    {
        _ollamaChatService = ollamaChatService;
        _skillCatalog = skillCatalog;
        _logger = logger ?? NullLogger<SkillSelector>.Instance;
    }

    public async Task<IReadOnlyList<SkillDefinition>> SelectSkillsAsync(
        string userMessage,
        int maxSkills = 1,
        CancellationToken cancellationToken = default)
    {
        if (maxSkills <= 0)
        {
            return [];
        }

        var skills = _skillCatalog.Skills;
        if (skills.Count == 0)
        {
            return [];
        }

        var catalogText = string.Join(
            "\n",
            skills.Select(skill => $"- {skill.Name}: {skill.Description}"));

        var messages = new List<OllamaMessage>
        {
            new("system", RouterSystemPrompt),
            new("user", $"Available skills:\n{catalogText}\n\nUser request:\n{userMessage}")
        };

        _logger.LogInformation("Routing user message to skill selector.");

        var response = await _ollamaChatService.ChatAsync(messages, [], cancellationToken);
        var responseText = response.Text?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(responseText) ||
            responseText.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("Skill selector returned no matching skill.");
            return [];
        }

        var selectedSkills = new List<SkillDefinition>();
        foreach (var skill in skills)
        {
            if (responseText.Contains(skill.Name, StringComparison.OrdinalIgnoreCase))
            {
                selectedSkills.Add(skill);
                if (selectedSkills.Count >= maxSkills)
                {
                    break;
                }
            }
        }

        if (selectedSkills.Count == 0)
        {
            _logger.LogWarning(
                "Skill selector response '{ResponseText}' did not match any known skill.",
                responseText);
            return [];
        }

        _logger.LogInformation(
            "Skill selector chose {SkillNames}.",
            string.Join(", ", selectedSkills.Select(skill => skill.Name)));

        return selectedSkills;
    }
}
