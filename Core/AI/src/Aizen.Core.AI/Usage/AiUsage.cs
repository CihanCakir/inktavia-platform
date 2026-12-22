using System.Collections.Concurrent;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Abstraction.Usage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aizen.Core.AI.Usage;

public sealed class AiCostCalculator : IAiCostCalculator
{
    private readonly IReadOnlyDictionary<string, ModelPrice> _prices;

    public AiCostCalculator(IOptions<AizenAiOptions> options)
    {
        _prices = options.Value.Pricing
            .GroupBy(p => p.ModelId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
    }

    public AiCost? Calculate(string modelId, long? inputTokens, long? outputTokens)
    {
        if (inputTokens is null && outputTokens is null) return null;
        if (!_prices.TryGetValue(modelId, out var price)) return null;

        var usd = (inputTokens ?? 0) * price.InputPerMillionUsd / 1_000_000m
                  + (outputTokens ?? 0) * price.OutputPerMillionUsd / 1_000_000m;
        return new AiCost(decimal.Round(usd, 6), price.PricingVersion);
    }
}

/// <summary>
/// Per-process spend counters. With several replicas each pod enforces the limits on its own share, so the
/// effective limit is up to replicas × limit; use a shared store (Redis) before relying on it in production.
/// </summary>
public sealed class InMemoryAiSpendStore : IAiSpendStore
{
    private readonly ConcurrentDictionary<string, decimal> _spend = new(StringComparer.Ordinal);

    public Task<decimal> GetAsync(string key, CancellationToken cancellationToken)
        => Task.FromResult(_spend.GetValueOrDefault(key));

    public Task AddAsync(string key, decimal usd, CancellationToken cancellationToken)
    {
        _spend.AddOrUpdate(key, usd, (_, current) => current + usd);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Daily (UTC), monthly (UTC), per-user daily and per-run limits from <see cref="BudgetOptions"/>. Logs a warning
/// once per limit and period when spend passes <see cref="BudgetOptions.WarnAtRatio"/> (MI-COST-01).
/// </summary>
public sealed class AiBudgetGuard : IAiBudgetGuard
{
    private readonly IAiSpendStore _store;
    private readonly TimeProvider _clock;
    private readonly BudgetOptions _options;
    private readonly ILogger<AiBudgetGuard>? _logger;
    private readonly ConcurrentDictionary<string, byte> _warned = new(StringComparer.Ordinal);

    public AiBudgetGuard(IAiSpendStore store, TimeProvider clock, IOptions<AizenAiOptions> options, ILogger<AiBudgetGuard>? logger = null)
    {
        _store = store;
        _clock = clock;
        _options = options.Value.Budget;
        _logger = logger;
        if (_options.WarnAtRatio is { } ratio && (ratio <= 0 || ratio > 1))
            throw new ArgumentOutOfRangeException(nameof(options), "AizenAI:Budget:WarnAtRatio must be in (0, 1].");
    }

    public async Task<AiBudgetDecision> CheckAsync(AiUsageScope scope, CancellationToken cancellationToken)
    {
        foreach (var (name, key, limit) in Limits(scope))
        {
            var spent = await _store.GetAsync(key, cancellationToken);
            if (spent >= limit) return new AiBudgetDecision(false, name, spent, limit);
            Warn(name, key, spent, limit);
        }

        return AiBudgetDecision.Allow;
    }

    /// <summary>Limits whose warning threshold was crossed in this process, for tests and diagnostics.</summary>
    public IReadOnlyCollection<string> WarnedKeys => _warned.Keys.ToList();

    private void Warn(string name, string key, decimal spent, decimal limit)
    {
        if (_options.WarnAtRatio is not { } ratio || limit <= 0 || spent < limit * ratio) return;
        if (!_warned.TryAdd(key, 0)) return;
        _logger?.LogWarning(
            "AI budget limit {LimitName} at {Percent}%: spent {SpentUsd} of {LimitUsd} USD ({LimitKey})",
            name, decimal.Round(spent / limit * 100m, 1), spent, limit, key);
    }

    public async Task AddSpendAsync(AiUsageScope scope, decimal usd, CancellationToken cancellationToken)
    {
        if (usd < 0) throw new ArgumentOutOfRangeException(nameof(usd));
        if (usd == 0) return;
        foreach (var key in Keys(scope)) await _store.AddAsync(key, usd, cancellationToken);
    }

    private IEnumerable<(string Name, string Key, decimal Limit)> Limits(AiUsageScope scope)
    {
        var day = Day();
        if (_options.DailyLimitUsd is { } daily) yield return ("daily", $"ai-spend:daily:{day}", daily);
        if (_options.MonthlyLimitUsd is { } monthly) yield return ("monthly", $"ai-spend:monthly:{Month()}", monthly);
        if (_options.PerUserDailyLimitUsd is { } user && scope.UserId is { } userId)
            yield return ("user-daily", $"ai-spend:user:{userId}:{day}", user);
        if (_options.PerRunLimitUsd is { } run && !string.IsNullOrEmpty(scope.RunId))
            yield return ("run", $"ai-spend:run:{scope.RunId}", run);
    }

    private IEnumerable<string> Keys(AiUsageScope scope)
    {
        var day = Day();
        yield return $"ai-spend:daily:{day}";
        yield return $"ai-spend:monthly:{Month()}";
        if (scope.UserId is { } userId) yield return $"ai-spend:user:{userId}:{day}";
        if (!string.IsNullOrEmpty(scope.RunId)) yield return $"ai-spend:run:{scope.RunId}";
    }

    private string Day() => _clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd");

    private string Month() => _clock.GetUtcNow().UtcDateTime.ToString("yyyyMM");
}

/// <summary>Writes invocation records to the log (and so to ELK/APM). Holds no prompt or answer text.</summary>
public sealed class LoggingAiInvocationRecorder : IAiInvocationRecorder
{
    private readonly ILogger<LoggingAiInvocationRecorder> _logger;

    public LoggingAiInvocationRecorder(ILogger<LoggingAiInvocationRecorder> logger) => _logger = logger;

    public Task RecordAsync(AiInvocationRecord r, CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "AI invocation {InvocationId} {Operation} {Provider}/{ModelId} prompt {PromptId}@{PromptVersion} " +
            "outcome {Outcome} {DurationMs} ms tokens {InputTokens}/{OutputTokens} cost {CostUsd} USD ({PricingVersion}) " +
            "run {RunId} feature {Feature} correlation {CorrelationId} error {ErrorCode}",
            r.Id, r.Operation, r.Provider, r.ModelId, r.PromptId, r.PromptVersion, r.Outcome,
            (long)r.Duration.TotalMilliseconds, r.InputTokens, r.OutputTokens, r.CostUsd, r.PricingVersion,
            r.Scope.RunId, r.Scope.Feature, r.CorrelationId, r.ErrorCode);
        return Task.CompletedTask;
    }
}
