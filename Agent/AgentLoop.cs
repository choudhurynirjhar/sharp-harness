using AgentHarness.Memory;
using AgentHarness.Ollama;
using AgentHarness.Skills;
using AgentHarness.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentHarness.Agent;

public sealed class AgentLoop
{
    private const int MaxSteps = 10;
    private readonly OllamaChatService _ollamaChatService;
    private readonly ToolRegistry _toolRegistry;
    private readonly AgentMemory _agentMemory;
    private readonly SkillSelector? _skillSelector;
    private readonly ILogger<AgentLoop> _logger;

    public AgentLoop(
        OllamaChatService ollamaChatService,
        ToolRegistry toolRegistry,
        AgentMemory agentMemory,
        SkillSelector? skillSelector = null,
        ILogger<AgentLoop>? logger = null)
    {
        _ollamaChatService = ollamaChatService;
        _toolRegistry = toolRegistry;
        _agentMemory = agentMemory;
        _skillSelector = skillSelector;
        _logger = logger ?? NullLogger<AgentLoop>.Instance;
    }

    public async Task<AgentRunResult> RunAsync(string userMessage, CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.UtcNow;
        _logger.LogInformation("Starting agent loop for user message with length {MessageLength}.", userMessage.Length);

        _toolRegistry.ResetActiveSkills();

        var messages = new List<OllamaMessage>(
            await _agentMemory.BuildContextMessagesAsync(userMessage, cancellationToken));

        if (_skillSelector is not null)
        {
            var selectedSkills = await _skillSelector.SelectSkillsAsync(userMessage, cancellationToken: cancellationToken);
            foreach (var skill in selectedSkills)
            {
                _toolRegistry.ActivateSkill(skill.Name);
                _logger.LogInformation("Pre-activated skill {SkillName}.", skill.Name);
            }

            if (selectedSkills.Count > 0)
            {
                InjectSelectedSkillInstructions(messages, selectedSkills);
            }
        }

        var totalPromptTokens = 0;
        var totalCompletionTokens = 0;

        for (var step = 0; step < MaxSteps; step++)
        {
            _logger.LogInformation("Agent loop step {Step} started.", step + 1);

            var tools = _toolRegistry.GetToolDefinitions();
            var response = await _ollamaChatService.ChatAsync(messages, tools, cancellationToken);
            messages.Add(response.AssistantMessage);

            if (response.Usage is not null)
            {
                totalPromptTokens += response.Usage.PromptEvalCount ?? 0;
                totalCompletionTokens += response.Usage.EvalCount ?? 0;
            }

            if (response.ToolCalls.Count == 0)
            {
                var duration = DateTimeOffset.UtcNow - startedAt;
                var assistantResponse = response.Text ?? string.Empty;

                _logger.LogInformation(
                    "Agent loop completed at step {Step}. TotalPromptTokens={TotalPromptTokens} TotalCompletionTokens={TotalCompletionTokens} TotalTokens={TotalTokens}",
                    step + 1,
                    totalPromptTokens,
                    totalCompletionTokens,
                    totalPromptTokens + totalCompletionTokens);

                await _agentMemory.RecordTurnAsync(userMessage, assistantResponse, cancellationToken);

                return new AgentRunResult(
                    assistantResponse,
                    step + 1,
                    totalPromptTokens,
                    totalCompletionTokens,
                    duration);
            }

            foreach (var call in response.ToolCalls)
            {
                _logger.LogInformation("Executing tool {ToolName}.", call.Name);
                var toolResult = await _toolRegistry.InvokeAsync(call.Name, call.Arguments, cancellationToken);
                messages.Add(new OllamaMessage("tool", toolResult, call.Name));
                _logger.LogInformation("Tool {ToolName} completed with result length {ResultLength}.", call.Name, toolResult.Length);
            }
        }

        throw new InvalidOperationException($"Agent exceeded max steps ({MaxSteps}).");
    }

    private static void InjectSelectedSkillInstructions(
        List<OllamaMessage> messages,
        IReadOnlyList<SkillDefinition> selectedSkills)
    {
        var userMessageIndex = messages.FindLastIndex(message =>
            string.Equals(message.Role, "user", StringComparison.Ordinal));

        for (var index = selectedSkills.Count - 1; index >= 0; index--)
        {
            var skill = selectedSkills[index];
            var instructionMessage = new OllamaMessage(
                "system",
                $"Active skill: {skill.Name}\n\n{skill.Instructions.Trim()}");

            if (userMessageIndex >= 0)
            {
                messages.Insert(userMessageIndex, instructionMessage);
            }
            else
            {
                messages.Add(instructionMessage);
            }
        }
    }
}
