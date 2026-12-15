using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.Application.Assessment;

/// <summary>Bound from <c>MarineIntelligence:Safety</c>. Per-language safety text and danger keyword lists —
/// decision 7: safety is not the model's call alone, and emergency numbers come from config, never the model.
/// <see cref="Text"/> values are the complete message the owner sees, including the local emergency number —
/// an operator edits them per deployment; nothing here interpolates a number at runtime.</summary>
public sealed class SafetyOptions
{
    public const string SectionName = "MarineIntelligence:Safety";

    /// <summary>language code (tr|en|ar) -> full safety text, e.g. "...call the coast guard on 158...".</summary>
    public Dictionary<string, string> Text { get; set; } = new();

    /// <summary>language code -> danger keywords (fire, smoke, flooding/water ingress, fuel/gas smell,
    /// man overboard) that force <c>danger</c> even if the model says otherwise.</summary>
    public Dictionary<string, List<string>> Keywords { get; set; } = new();
}

public interface ISafetyPolicy
{
    /// <summary>True when <paramref name="textRedacted"/> contains a configured danger keyword for
    /// <paramref name="language"/>. Checked against the owner's text AND clarification answers.</summary>
    bool ForcesDanger(string textRedacted, string language);

    /// <summary>The server-side safety text for <paramref name="language"/>, falling back to English.</summary>
    string GetSafetyText(string language);
}

public sealed class SafetyPolicy : ISafetyPolicy
{
    private readonly IOptionsMonitor<SafetyOptions> _options;

    public SafetyPolicy(IOptionsMonitor<SafetyOptions> options)
    {
        _options = options;
    }

    public bool ForcesDanger(string textRedacted, string language)
    {
        if (string.IsNullOrEmpty(textRedacted)) return false;
        var options = _options.CurrentValue;
        return options.Keywords.TryGetValue(language, out var keywords) && keywords.Count > 0 &&
               keywords.Any(keyword => textRedacted.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    public string GetSafetyText(string language)
    {
        var options = _options.CurrentValue;
        if (options.Text.TryGetValue(language, out var text) && !string.IsNullOrWhiteSpace(text)) return text;
        return options.Text.TryGetValue("en", out var fallback) ? fallback : string.Empty;
    }
}
