using System.Diagnostics;
using Aizen.Core.AI.Abstraction.Embeddings;
using Aizen.Core.AI.Abstraction.Usage;
using Microsoft.Extensions.AI;

namespace Aizen.Core.AI.Gateway;

/// <summary>
/// <see cref="IAizenEmbeddingService"/> over any Microsoft.Extensions.AI embedding generator (Ollama, OpenAI,
/// Azure OpenAI). Adds the purpose prefix, checks dimensions and records each batch.
/// </summary>
public sealed class ExtensionsAiEmbeddingService : IAizenEmbeddingService
{
    private static readonly AiUsageScope SystemScope = new(Feature: "embedding");

    private readonly IEmbeddingGenerator<string, Embedding<float>> _generator;
    private readonly EmbeddingModelOptions _options;
    private readonly IAiInvocationRecorder _recorder;
    private readonly IAiCostCalculator _costs;
    private readonly IAiBudgetGuard _budget;
    private readonly TimeProvider _clock;

    public ExtensionsAiEmbeddingService(
        IEmbeddingGenerator<string, Embedding<float>> generator,
        EmbeddingModelOptions options,
        IAiInvocationRecorder recorder,
        IAiCostCalculator costs,
        IAiBudgetGuard budget,
        TimeProvider clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ModelId);
        if (options.Dimensions < 1) throw new ArgumentOutOfRangeException(nameof(options), "Embedding dimensions must be configured.");
        _generator = generator;
        _options = options;
        _recorder = recorder;
        _costs = costs;
        _budget = budget;
        _clock = clock;
    }

    public string ModelId => _options.ModelId;
    public int Dimensions => _options.Dimensions;

    public async Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedAsync(
        IReadOnlyList<string> texts, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(texts);
        if (texts.Count == 0) return Array.Empty<ReadOnlyMemory<float>>();

        var started = _clock.GetUtcNow().UtcDateTime;
        var decision = await _budget.CheckAsync(SystemScope, cancellationToken);
        if (!decision.Allowed)
        {
            await RecordAsync(started, TimeSpan.Zero, null, AiInvocationOutcome.BudgetExceeded, decision.LimitName);
            throw new AiBudgetExceededException(decision);
        }

        var prefix = purpose == EmbeddingPurpose.Query ? _options.QueryPrefix : _options.DocumentPrefix;
        var inputs = prefix.Length == 0 ? texts : texts.Select(t => prefix + t).ToList();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);
        var watch = Stopwatch.StartNew();
        GeneratedEmbeddings<Embedding<float>> generated;
        try
        {
            generated = await _generator.GenerateAsync(
                inputs, new EmbeddingGenerationOptions { ModelId = _options.ModelId }, timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            await RecordAsync(started, watch.Elapsed, null, AiInvocationOutcome.TimedOut, "timeout");
            throw new TimeoutException($"Embedding call exceeded {_options.Timeout}.");
        }
        catch (Exception e)
        {
            await RecordAsync(started, watch.Elapsed, null, AiInvocationOutcome.Failed, e.GetType().Name);
            throw;
        }

        await RecordAsync(started, watch.Elapsed, generated.Usage?.InputTokenCount, AiInvocationOutcome.Succeeded, null);

        if (generated.Count != texts.Count)
            throw new InvalidOperationException($"Expected {texts.Count} embeddings, got {generated.Count}.");
        var vectors = generated.Select(e => e.Vector).ToList();
        if (vectors.Any(v => v.Length != _options.Dimensions))
            throw new InvalidOperationException($"Model '{_options.ModelId}' did not return {_options.Dimensions}-dimensional vectors.");
        return vectors;
    }

    private async Task RecordAsync(DateTime started, TimeSpan duration, long? inputTokens, AiInvocationOutcome outcome, string? errorCode)
    {
        var cost = _costs.Calculate(_options.ModelId, inputTokens, 0);
        if (cost is not null) await _budget.AddSpendAsync(SystemScope, cost.Usd, CancellationToken.None);

        await _recorder.RecordAsync(new AiInvocationRecord(
            Guid.NewGuid(), AiOperationKind.Embedding, _options.Provider, _options.ModelId, null, null, SystemScope,
            Activity.Current?.TraceId.ToString(), started, duration, inputTokens, null, cost?.Usd, cost?.PricingVersion,
            outcome, errorCode), CancellationToken.None);
    }
}
