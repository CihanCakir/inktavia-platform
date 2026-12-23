using Aizen.Modules.Notification.Domain.Interface.Service;
using System.Text.RegularExpressions;

namespace Aizen.Modules.Notification.Application.Services;

public sealed class TemplateInterpolator : ITemplateInterpolator
{
    private static readonly Regex _placeholder = new(@"\{\{(\w+)\}\}", RegexOptions.Compiled);

    public string Interpolate(string template, IReadOnlyDictionary<string, string> variables)
    {
        return _placeholder.Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            return variables.TryGetValue(key, out var value) ? value : match.Value;
        });
    }

    public string? TryInterpolateStrict(
        string template,
        IReadOnlyDictionary<string, string> variables,
        out IReadOnlyList<string> missingKeys)
    {
        // One regex pass. A partial result is never returned when a key is absent.
        List<string>? missing = null;
        var rendered = _placeholder.Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            if (variables.TryGetValue(key, out var value)) return value;
            missing ??= new List<string>();
            if (!missing.Contains(key)) missing.Add(key);
            return string.Empty;
        });
        missingKeys = missing ?? (IReadOnlyList<string>)Array.Empty<string>();
        return missing is null ? rendered : null;
    }

    public IReadOnlyList<string> ExtractPlaceholders(string? template)
    {
        if (string.IsNullOrEmpty(template))
            return Array.Empty<string>();

        List<string>? found = null;
        foreach (Match m in _placeholder.Matches(template))
        {
            var key = m.Groups[1].Value;
            found ??= new List<string>();
            if (!found.Contains(key))
                found.Add(key);
        }

        return found ?? (IReadOnlyList<string>)Array.Empty<string>();
    }
}
