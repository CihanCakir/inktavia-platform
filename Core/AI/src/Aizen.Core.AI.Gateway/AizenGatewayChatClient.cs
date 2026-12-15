using System.Diagnostics;
using System.Runtime.CompilerServices;
using Aizen.Core.AI.Abstraction.Privacy;
using Aizen.Core.AI.Abstraction.Usage;
using Microsoft.Extensions.AI;

namespace Aizen.Core.AI.Gateway;

/// <summary>
/// The Model Gateway (MI-A6-002) as an <see cref="IChatClient"/> decorator, so it also sits under Microsoft
/// Agent Framework agents. Per call it: checks the budget, redacts outgoing text, applies the timeout, and records
/// one <see cref="AiInvocationRecord"/> with tokens and cost, also for failures.
/// </summary>
public sealed class AizenGatewayChatClient : DelegatingChatClient
{
    private readonly ChatModelOptions _options;
    private readonly ISensitiveDataRedactor _redactor;
    private readonly IAiInvocationRecorder _recorder;
    private readonly IAiCostCalculator _costs;
    private readonly IAiBudgetGuard _budget;
    private readonly TimeProvider _clock;

    public AizenGatewayChatClient(
        IChatClient innerClient,
        ChatModelOptions options,
        ISensitiveDataRedactor redactor,
        IAiInvocationRecorder recorder,
        IAiCostCalculator costs,
        IAiBudgetGuard budget,
        TimeProvider clock)
        : base(innerClient)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ModelId);
        _options = options;
        _redactor = redactor;
        _recorder = recorder;
        _costs = costs;
        _budget = budget;
        _clock = clock;
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var (context, providerOptions) = AiCallContext.Take(options);
        var started = _clock.GetUtcNow().UtcDateTime;
        await EnsureBudgetAsync(context, started, cancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);
        var watch = Stopwatch.StartNew();
        try
        {
            var response = await base.GetResponseAsync(Prepare(messages), WithModel(providerOptions), timeout.Token);
            await RecordAsync(context, started, watch.Elapsed, response.ModelId,
                response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount, AiInvocationOutcome.Succeeded, null);
            return response;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            await RecordAsync(context, started, watch.Elapsed, null, null, null, AiInvocationOutcome.TimedOut, "timeout");
            throw new TimeoutException($"Model call exceeded {_options.Timeout}.");
        }
        catch (OperationCanceledException)
        {
            await RecordAsync(context, started, watch.Elapsed, null, null, null, AiInvocationOutcome.Cancelled, "cancelled");
            throw;
        }
        catch (Exception e)
        {
            await RecordAsync(context, started, watch.Elapsed, null, null, null, AiInvocationOutcome.Failed, e.GetType().Name);
            throw;
        }
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (context, providerOptions) = AiCallContext.Take(options);
        var started = _clock.GetUtcNow().UtcDateTime;
        await EnsureBudgetAsync(context, started, cancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);
        var watch = Stopwatch.StartNew();
        long? input = null, output = null;
        string? modelId = null;

        await using var updates = base
            .GetStreamingResponseAsync(Prepare(messages), WithModel(providerOptions), timeout.Token)
            .GetAsyncEnumerator(timeout.Token);

        while (true)
        {
            ChatResponseUpdate update;
            try
            {
                if (!await updates.MoveNextAsync()) break;
                update = updates.Current;
            }
            catch (Exception e)
            {
                var (outcome, code) = e switch
                {
                    OperationCanceledException when timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested
                        => (AiInvocationOutcome.TimedOut, "timeout"),
                    OperationCanceledException => (AiInvocationOutcome.Cancelled, "cancelled"),
                    _ => (AiInvocationOutcome.Failed, e.GetType().Name),
                };
                await RecordAsync(context, started, watch.Elapsed, modelId, input, output, outcome, code);
                if (outcome == AiInvocationOutcome.TimedOut) throw new TimeoutException($"Model call exceeded {_options.Timeout}.");
                throw;
            }

            modelId ??= update.ModelId;
            foreach (var usage in update.Contents.OfType<UsageContent>())
            {
                input = usage.Details.InputTokenCount ?? input;
                output = usage.Details.OutputTokenCount ?? output;
            }

            yield return update;
        }

        await RecordAsync(context, started, watch.Elapsed, modelId, input, output, AiInvocationOutcome.Succeeded, null);
    }

    private async Task EnsureBudgetAsync(AiCallContext context, DateTime started, CancellationToken cancellationToken)
    {
        var decision = await _budget.CheckAsync(context.Scope, cancellationToken);
        if (decision.Allowed) return;

        await RecordAsync(context, started, TimeSpan.Zero, null, null, null, AiInvocationOutcome.BudgetExceeded, decision.LimitName);
        throw new AiBudgetExceededException(decision);
    }

    private ChatOptions WithModel(ChatOptions? options)
    {
        var result = options?.Clone() ?? new ChatOptions();
        result.ModelId ??= _options.ModelId;
        return result;
    }

    private IEnumerable<ChatMessage> Prepare(IEnumerable<ChatMessage> messages)
    {
        if (!_options.RedactInput) return messages;

        return messages.Select(message =>
        {
            if (!message.Contents.OfType<TextContent>().Any()) return message;

            var contents = message.Contents
                .Select(content => content is TextContent text ? new TextContent(_redactor.Redact(text.Text ?? string.Empty).Text) : content)
                .ToList();
            return new ChatMessage(message.Role, contents) { AuthorName = message.AuthorName };
        }).ToList();
    }

    private async Task RecordAsync(
        AiCallContext context, DateTime started, TimeSpan duration, string? responseModel,
        long? inputTokens, long? outputTokens, AiInvocationOutcome outcome, string? errorCode)
    {
        var modelId = responseModel ?? _options.ModelId;
        var cost = _costs.Calculate(modelId, inputTokens, outputTokens) ?? _costs.Calculate(_options.ModelId, inputTokens, outputTokens);
        if (cost is not null) await _budget.AddSpendAsync(context.Scope, cost.Usd, CancellationToken.None);

        await _recorder.RecordAsync(new AiInvocationRecord(
            Guid.NewGuid(), AiOperationKind.Chat, _options.Provider, modelId, context.PromptId, context.PromptVersion,
            context.Scope, context.CorrelationId ?? Activity.Current?.TraceId.ToString(), started, duration,
            inputTokens, outputTokens, cost?.Usd, cost?.PricingVersion, outcome, errorCode), CancellationToken.None);
    }
}
