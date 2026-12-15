using System.Text.RegularExpressions;
using Aizen.Core.AI.Abstraction.Prompts;

namespace Aizen.Core.AI.Prompts;

/// <summary>Prompts registered in code (see <c>AddAizenAIPrompt</c>). Ids are lower-case with dots and dashes.</summary>
public sealed partial class InMemoryPromptCatalog : IPromptCatalog
{
    private readonly IReadOnlyDictionary<string, SortedList<int, PromptTemplate>> _prompts;

    public InMemoryPromptCatalog(IEnumerable<PromptTemplate> templates)
    {
        var prompts = new Dictionary<string, SortedList<int, PromptTemplate>>(StringComparer.Ordinal);
        foreach (var template in templates)
        {
            if (!IdPattern().IsMatch(template.Id)) throw new ArgumentException($"Invalid prompt id '{template.Id}'.");
            if (template.Version < 1) throw new ArgumentException($"Prompt '{template.Id}' has an invalid version.");
            ArgumentException.ThrowIfNullOrWhiteSpace(template.Text);

            var versions = prompts.TryGetValue(template.Id, out var existing) ? existing : prompts[template.Id] = new();
            if (!versions.TryAdd(template.Version, template))
                throw new ArgumentException($"Prompt '{template.Id}' version {template.Version} is registered twice.");
        }

        _prompts = prompts;
    }

    public PromptTemplate GetLatest(string id) => Versions(id).Values[^1];

    public PromptTemplate Get(string id, int version)
        => Versions(id).TryGetValue(version, out var template)
            ? template
            : throw new KeyNotFoundException($"Prompt '{id}' has no version {version}.");

    public RenderedPrompt Render(string id, IReadOnlyDictionary<string, string> values, int? version = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        var template = version is null ? GetLatest(id) : Get(id, version.Value);

        var placeholders = Placeholder().Matches(template.Text).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var missing = placeholders.Where(p => !values.ContainsKey(p)).OrderBy(p => p, StringComparer.Ordinal).ToList();
        var unused = values.Keys.Where(k => !placeholders.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        if (missing.Count > 0 || unused.Count > 0)
            throw new ArgumentException(
                $"Prompt '{id}' v{template.Version}: missing [{string.Join(", ", missing)}], unused [{string.Join(", ", unused)}].");

        // One pass, so a value that itself contains "{{x}}" is not substituted again.
        var text = Placeholder().Replace(template.Text, m => values[m.Groups[1].Value]);
        return new RenderedPrompt(template.Id, template.Version, text);
    }

    private SortedList<int, PromptTemplate> Versions(string id)
        => _prompts.TryGetValue(id, out var versions) ? versions : throw new KeyNotFoundException($"Prompt '{id}' is not registered.");

    [GeneratedRegex(@"\{\{\s*([A-Za-z][A-Za-z0-9_]*)\s*\}\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"^[a-z0-9]+(?:[.-][a-z0-9]+)*$")]
    private static partial Regex IdPattern();
}
