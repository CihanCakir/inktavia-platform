using Aizen.Core.AI.Abstraction.Prompts;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.AiSmoke;

/// <summary>
/// Sends three fixed, data-free prompts ("reply with the single word OK in <language>") through the registered
/// <see cref="Microsoft.Extensions.AI.IChatClient"/>, one per language, so the admin can confirm the provider,
/// model id and gateway wiring work without touching anything user-facing. No prompt or answer text is returned
/// or stored — only metadata (MI-A6-003 / A15).
/// </summary>
public sealed class SendAiSmokeCommand : AizenCommand<IReadOnlyList<AiSmokeResultDto>>
{
}

/// <summary>
/// One language's result. <see cref="InvocationId"/> is the correlation id this handler generated and attached to
/// the call via <see cref="Aizen.Core.AI.Gateway.AiCallContext.CorrelationId"/> — the gateway's own internal
/// invocation id is never returned to the caller, so this is the key an operator uses to find the row in
/// <c>marineintelligence.ai_invocations</c> (<c>WHERE correlation_id = ...</c>).
/// </summary>
public sealed record AiSmokeResultDto(
    string Language,
    string ModelId,
    long LatencyMs,
    long? InputTokens,
    long? OutputTokens,
    decimal? CostUsd,
    string Outcome,
    Guid InvocationId);

public sealed class SendAiSmokeCommandHandler : AizenCommandHandler<SendAiSmokeCommand, IReadOnlyList<AiSmokeResultDto>>
{
    // Fixed, data-free: the only variable is which language Claude is asked to reply in.
    private static readonly (string Code, string Language)[] Targets =
    {
        ("tr", "Turkish"),
        ("en", "English"),
        ("ar", "Arabic"),
    };

    private const string PromptId = "mi.smoke";

    private readonly Microsoft.Extensions.AI.IChatClient _chatClient;
    private readonly IPromptCatalog _catalog;
    private readonly IAiCostCalculator _costs;
    private readonly Aizen.Core.InfoAccessor.Abstraction.IAizenInfoAccessor _info;

    public override bool IsTransactional => false;

    public SendAiSmokeCommandHandler(
        Microsoft.Extensions.AI.IChatClient chatClient,
        IPromptCatalog catalog,
        IAiCostCalculator costs,
        Aizen.Core.InfoAccessor.Abstraction.IAizenInfoAccessor info)
    {
        _chatClient = chatClient;
        _catalog = catalog;
        _costs = costs;
        _info = info;
    }

    public override async Task<IReadOnlyList<AiSmokeResultDto>?> Handle(SendAiSmokeCommand request, CancellationToken cancellationToken)
    {
        var userId = _info.UserInfoAccessor.UserInfo.UserId;
        var results = new List<AiSmokeResultDto>(Targets.Length);

        foreach (var (code, language) in Targets)
        {
            var prompt = _catalog.Render(PromptId, new Dictionary<string, string> { ["language"] = language });
            var invocationId = Guid.NewGuid();
            var context = new Aizen.Core.AI.Gateway.AiCallContext(
                new AiUsageScope(UserId: userId, Feature: "smoke"),
                PromptId: prompt.Id,
                PromptVersion: prompt.Version,
                CorrelationId: invocationId.ToString());
            var options = context.ApplyTo(null);

            var watch = System.Diagnostics.Stopwatch.StartNew();

            // Deliberately no try/catch: this layer does not know (and must not need to know) about
            // provider-specific exception types. Any failure — provider not configured, budget exceeded, a real
            // provider error — aborts the whole smoke check and propagates to the controller, which is the one
            // place able to tell "not configured" apart from "unexpected" and answer accordingly.
            var response = await _chatClient.GetResponseAsync(
                new[] { new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, prompt.Text) },
                options,
                cancellationToken);

            var inputTokens = response.Usage?.InputTokenCount;
            var outputTokens = response.Usage?.OutputTokenCount;
            var modelId = response.ModelId ?? string.Empty;
            var cost = _costs.Calculate(modelId, inputTokens, outputTokens)?.Usd;

            results.Add(new AiSmokeResultDto(
                code, modelId, watch.ElapsedMilliseconds, inputTokens, outputTokens, cost,
                nameof(AiInvocationOutcome.Succeeded), invocationId));
        }

        return results;
    }
}
