using Aizen.Core.AI.Abstraction.Usage;
using Microsoft.Extensions.AI;

namespace Aizen.Core.AI.Gateway;

/// <summary>
/// Per-call attribution carried in <see cref="ChatOptions.AdditionalProperties"/> from the caller to the gateway.
/// The gateway removes these keys before the request reaches the provider.
/// </summary>
public sealed record AiCallContext(
    AiUsageScope Scope,
    string? PromptId = null,
    int? PromptVersion = null,
    string? CorrelationId = null)
{
    internal const string Key = "aizen.call-context";

    public ChatOptions ApplyTo(ChatOptions? options)
    {
        var target = options?.Clone() ?? new ChatOptions();
        target.AdditionalProperties ??= new AdditionalPropertiesDictionary();
        target.AdditionalProperties[Key] = this;
        return target;
    }

    internal static (AiCallContext Context, ChatOptions? Options) Take(ChatOptions? options)
    {
        if (options?.AdditionalProperties is null || !options.AdditionalProperties.TryGetValue(Key, out var value))
            return (new AiCallContext(new AiUsageScope()), options);

        var cleaned = options.Clone();
        cleaned.AdditionalProperties!.Remove(Key);
        if (cleaned.AdditionalProperties.Count == 0) cleaned.AdditionalProperties = null;
        return (value as AiCallContext ?? new AiCallContext(new AiUsageScope()), cleaned);
    }
}
