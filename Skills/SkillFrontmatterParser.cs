using System.Text;

namespace AgentHarness.Skills;

public static class SkillFrontmatterParser
{
    public static (SkillFrontmatter Frontmatter, string Instructions) Parse(string content)
    {
        if (!content.StartsWith("---", StringComparison.Ordinal))
        {
            throw new FormatException("SKILL.md must start with YAML frontmatter delimited by ---.");
        }

        var endIndex = content.IndexOf("\n---", 3, StringComparison.Ordinal);
        if (endIndex < 0)
        {
            throw new FormatException("SKILL.md frontmatter is missing a closing --- delimiter.");
        }

        var frontmatterText = content[4..endIndex].Trim();
        var instructions = content[(endIndex + 4)..].TrimStart('\r', '\n');

        return (ParseFrontmatter(frontmatterText), instructions);
    }

    private static SkillFrontmatter ParseFrontmatter(string frontmatterText)
    {
        string? name = null;
        string? description = null;
        var builtinTools = new List<string>();
        string? currentListKey = null;

        foreach (var rawLine in frontmatterText.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
            {
                currentListKey = null;
                continue;
            }

            if (line.StartsWith("  - ", StringComparison.Ordinal) ||
                line.StartsWith("- ", StringComparison.Ordinal))
            {
                if (!string.Equals(currentListKey, "tools", StringComparison.Ordinal))
                {
                    continue;
                }

                var item = line.TrimStart().TrimStart('-').Trim();
                if (!string.IsNullOrWhiteSpace(item))
                {
                    builtinTools.Add(item);
                }

                continue;
            }

            currentListKey = null;
            var separatorIndex = line.IndexOf(':');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();

            switch (key)
            {
                case "name":
                    name = Unquote(value);
                    break;
                case "description":
                    description = Unquote(value);
                    break;
                case "tools":
                    currentListKey = "tools";
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        builtinTools.Add(Unquote(value));
                    }

                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new FormatException("SKILL.md frontmatter must include a non-empty 'name'.");
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            throw new FormatException("SKILL.md frontmatter must include a non-empty 'description'.");
        }

        return new SkillFrontmatter(name, description, builtinTools);
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 &&
            ((value.StartsWith('"') && value.EndsWith('"')) ||
             (value.StartsWith('\'') && value.EndsWith('\''))))
        {
            return value[1..^1];
        }

        return value;
    }
}

public sealed record SkillFrontmatter(
    string Name,
    string Description,
    IReadOnlyList<string> BuiltinToolNames);
