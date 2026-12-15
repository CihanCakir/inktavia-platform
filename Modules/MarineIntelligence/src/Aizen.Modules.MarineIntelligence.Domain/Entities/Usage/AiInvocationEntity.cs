using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.Domain;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Usage;

/// <summary>
/// Durable copy of one <see cref="AiInvocationRecord"/>: who spent what on which model, and how the call ended.
/// Append-only and text-free: it never holds a prompt or an answer (MI-A6-003).
/// </summary>
[DocumentationInfo("AI invocation entity", "Ledger row for one model call: tokens, duration, cost, outcome and attribution.")]
[NoMessagebusSync]
public sealed class AiInvocationEntity : AizenEntityWithAudit
{
    public const int ProviderMaxLength = 64;
    public const int ModelIdMaxLength = 128;
    public const int PromptIdMaxLength = 128;
    public const int RunIdMaxLength = 64;
    public const int FeatureMaxLength = 64;
    public const int CorrelationIdMaxLength = 64;
    public const int PricingVersionMaxLength = 64;
    public const int ErrorCodeMaxLength = 100;

    private AiInvocationEntity() { }

    public Guid InvocationId { get; private set; }
    public AiOperationKind Operation { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string ModelId { get; private set; } = string.Empty;
    public string? PromptId { get; private set; }
    public int? PromptVersion { get; private set; }
    public long? UserId { get; private set; }
    public string? RunId { get; private set; }
    public string? Feature { get; private set; }
    public string? CorrelationId { get; private set; }
    public DateTime StartedAt { get; private set; }
    public long DurationMs { get; private set; }
    public long? InputTokens { get; private set; }
    public long? OutputTokens { get; private set; }
    public decimal? CostUsd { get; private set; }
    public string? PricingVersion { get; private set; }
    public AiInvocationOutcome Outcome { get; private set; }
    public string? ErrorCode { get; private set; }

    public static AiInvocationEntity Create(AiInvocationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(record.Scope);
        if (record.Id == Guid.Empty) throw new ArgumentException("Invocation id is required.", nameof(record));
        if (!Enum.IsDefined(record.Operation) || !Enum.IsDefined(record.Outcome))
            throw new ArgumentOutOfRangeException(nameof(record));

        return new AiInvocationEntity
        {
            InvocationId = record.Id,
            Operation = record.Operation,
            Provider = Fit(record.Provider, ProviderMaxLength) ?? string.Empty,
            ModelId = Fit(record.ModelId, ModelIdMaxLength) ?? string.Empty,
            PromptId = Fit(record.PromptId, PromptIdMaxLength),
            PromptVersion = record.PromptVersion,
            UserId = record.Scope.UserId,
            RunId = Fit(record.Scope.RunId, RunIdMaxLength),
            Feature = Fit(record.Scope.Feature, FeatureMaxLength),
            CorrelationId = Fit(record.CorrelationId, CorrelationIdMaxLength),
            StartedAt = ToUtc(record.StartedAtUtc),
            DurationMs = Math.Max(0, (long)record.Duration.TotalMilliseconds),
            InputTokens = record.InputTokens,
            OutputTokens = record.OutputTokens,
            CostUsd = record.CostUsd,
            PricingVersion = Fit(record.PricingVersion, PricingVersionMaxLength),
            Outcome = record.Outcome,
            ErrorCode = Fit(record.ErrorCode, ErrorCodeMaxLength),
            IsActive = true,
        };
    }

    /// <summary>Attribution fields come from callers; an oversized value is cut instead of losing the row.</summary>
    private static string? Fit(string? value, int maxLength)
        => string.IsNullOrEmpty(value) ? value : value.Length <= maxLength ? value : value[..maxLength];

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
