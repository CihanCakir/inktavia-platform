namespace Aizen.Core.AI.Abstraction.Prompts;

/// <summary>
/// A versioned prompt. Placeholders use <c>{{name}}</c>. A published version is never edited: change means a new
/// version, so every invocation record can say exactly which text produced it.
/// </summary>
public sealed record PromptTemplate(string Id, int Version, string Text, string? Description = null);

public sealed record RenderedPrompt(string Id, int Version, string Text);

public interface IPromptCatalog
{
    /// <summary>Highest registered version.</summary>
    PromptTemplate GetLatest(string id);

    PromptTemplate Get(string id, int version);

    /// <summary>
    /// Fills placeholders. Throws when a placeholder has no value or a value has no placeholder, so a renamed
    /// variable fails in tests instead of silently sending an incomplete prompt.
    /// </summary>
    RenderedPrompt Render(string id, IReadOnlyDictionary<string, string> values, int? version = null);
}
