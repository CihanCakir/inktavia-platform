using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aizen.Core.AI.Abstraction.Output;

namespace Aizen.Core.AI.Output;

/// <summary>
/// Strict parser for model output that is supposed to be JSON. Unknown properties, missing <c>required</c>
/// members and DataAnnotations failures all make the result invalid, so a malformed answer never becomes a
/// tool call or a stored record.
/// </summary>
public static class StructuredOutputParser
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static StructuredOutputResult<T> Parse<T>(string? raw) where T : class
    {
        if (string.IsNullOrWhiteSpace(raw)) return Invalid<T>("The answer is empty.");

        T? value;
        try
        {
            value = JsonSerializer.Deserialize<T>(StripFence(raw), Options);
        }
        catch (JsonException e)
        {
            return Invalid<T>($"Not valid JSON for {typeof(T).Name}: {e.Message}");
        }

        if (value is null) return Invalid<T>("The answer is null.");

        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(value, new ValidationContext(value), results, validateAllProperties: true))
            return new StructuredOutputResult<T>(null, results.Select(r => r.ErrorMessage ?? "Invalid value.").ToList());

        return new StructuredOutputResult<T>(value, Array.Empty<string>());
    }

    private static string StripFence(string raw)
    {
        var text = raw.Trim();
        if (!text.StartsWith("```", StringComparison.Ordinal)) return text;

        var firstLineEnd = text.IndexOf('\n');
        var lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
        return firstLineEnd > 0 && lastFence > firstLineEnd ? text[(firstLineEnd + 1)..lastFence].Trim() : text;
    }

    private static StructuredOutputResult<T> Invalid<T>(string error) where T : class => new(null, new[] { error });
}
