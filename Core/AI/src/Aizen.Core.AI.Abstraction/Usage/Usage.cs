namespace Aizen.Core.AI.Abstraction.Usage;

public enum AiOperationKind
{
    Chat = 1,
    Embedding = 2,
}

public enum AiInvocationOutcome
{
    Succeeded = 1,
    Failed = 2,
    TimedOut = 3,
    Cancelled = 4,

    /// <summary>Not sent: a budget limit was reached.</summary>
    BudgetExceeded = 5,
}

/// <summary>Who is spending. Every field is optional; limits apply to the ones that are set.</summary>
public sealed record AiUsageScope(long? UserId = null, string? RunId = null, string? Feature = null);

/// <summary>
/// One model call, successful or not. Holds no prompt or answer text, only what is needed for cost, audit and
/// tracing (MI-A6-003).
/// </summary>
public sealed record AiInvocationRecord(
    Guid Id,
    AiOperationKind Operation,
    string Provider,
    string ModelId,
    string? PromptId,
    int? PromptVersion,
    AiUsageScope Scope,
    string? CorrelationId,
    DateTime StartedAtUtc,
    TimeSpan Duration,
    long? InputTokens,
    long? OutputTokens,
    decimal? CostUsd,
    string? PricingVersion,
    AiInvocationOutcome Outcome,
    string? ErrorCode);

public interface IAiInvocationRecorder
{
    Task RecordAsync(AiInvocationRecord record, CancellationToken cancellationToken);
}

/// <summary>List price per million tokens with its source, so a cost figure can be traced back.</summary>
public sealed class ModelPrice
{
    public string ModelId { get; set; } = string.Empty;
    public decimal InputPerMillionUsd { get; set; }
    public decimal OutputPerMillionUsd { get; set; }

    /// <summary>For example "anthropic-2026-11-25". Recorded on every invocation.</summary>
    public string PricingVersion { get; set; } = string.Empty;

    public string? Source { get; set; }
}

public sealed record AiCost(decimal Usd, string PricingVersion);

public interface IAiCostCalculator
{
    /// <returns>Null when no price is configured for the model; the call is still recorded, without cost.</returns>
    AiCost? Calculate(string modelId, long? inputTokens, long? outputTokens);
}

public sealed record AiBudgetDecision(bool Allowed, string? LimitName, decimal? SpentUsd, decimal? LimitUsd)
{
    public static AiBudgetDecision Allow { get; } = new(true, null, null, null);
}

public sealed class AiBudgetExceededException : InvalidOperationException
{
    public AiBudgetExceededException(AiBudgetDecision decision)
        : base($"AI budget limit '{decision.LimitName}' reached: spent {decision.SpentUsd} of {decision.LimitUsd} USD.")
        => Decision = decision;

    public AiBudgetDecision Decision { get; }
}

/// <summary>Checks spend before a call and records it afterwards.</summary>
public interface IAiBudgetGuard
{
    Task<AiBudgetDecision> CheckAsync(AiUsageScope scope, CancellationToken cancellationToken);

    Task AddSpendAsync(AiUsageScope scope, decimal usd, CancellationToken cancellationToken);
}

/// <summary>Running spend per limit key. The default store is per process; see the module docs before scaling out.</summary>
public interface IAiSpendStore
{
    Task<decimal> GetAsync(string key, CancellationToken cancellationToken);

    Task AddAsync(string key, decimal usd, CancellationToken cancellationToken);
}
