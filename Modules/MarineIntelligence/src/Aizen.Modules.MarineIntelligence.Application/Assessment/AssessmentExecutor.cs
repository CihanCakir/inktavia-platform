using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Aizen.Core.AI.Abstraction.Prompts;
using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Gateway;
using Aizen.Core.UnitOfWork.Abstraction;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;
using Aizen.Modules.MarineIntelligence.Application.Approval;
using Aizen.Modules.MarineIntelligence.Application.Tools;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.Application.Assessment;

/// <summary><see cref="AwaitingApproval"/> and <see cref="OutcomeUnknown"/> mean the segment ended there — not
/// that nothing happened; <see cref="Skipped"/> means this segment touched nothing (lease held by another, or
/// nothing yet to act on). <see cref="NeedsAttention"/> is the terminal reconciliation-exhausted state.</summary>
public enum AssessmentExecutionOutcome
{
    Succeeded, AwaitingUserInput, Failed, Skipped, AwaitingApproval, OutcomeUnknown, NeedsAttention
}

/// <summary>
/// Drives one assessment run (marine-intelligence/04, decisions 2-5): acquire/renew the lease, deterministically
/// fetch <c>get_vessel_context</c>, run the model loop (tool calls always through the gateway, never
/// auto-invoked), validate the final output, persist the assessment (+ a training example when the owner has
/// consent), and end the run. Runs entirely inside one DI scope per invocation — the background host
/// (<c>AssessmentRunnerService</c>) creates that scope. Each run step (the deterministic tool call, each
/// model-call iteration) gets its own span on the <c>Aizen.MarineIntelligence.Assessment</c> source, tagged with
/// step kind/status/result code only — never owner text, prompt text or model output.
/// </summary>
public sealed class AssessmentExecutor
{
    private static readonly ActivitySource Source = new("Aizen.MarineIntelligence.Assessment");
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);

    private readonly IAgentRunRepository _runRepository;
    private readonly MarineIntelligenceDbContext _db;
    private readonly IAizenUnitOfWork<MarineIntelligenceDbContext> _uow;
    private readonly ToolGateway _toolGateway;
    private readonly ToolRegistry _toolRegistry;
    private readonly IChatClient _chatClient;
    private readonly IPromptCatalog _promptCatalog;
    private readonly IAssessmentOutputValidator _outputValidator;
    private readonly IServiceCategoryCatalog _categories;
    private readonly ISafetyPolicy _safetyPolicy;
    private readonly TimeProvider _timeProvider;
    private readonly AssessmentOptions _options;
    private readonly ApprovalOptions _approvalOptions;

    public AssessmentExecutor(
        IAgentRunRepository runRepository, MarineIntelligenceDbContext db, IAizenUnitOfWork<MarineIntelligenceDbContext> uow,
        ToolGateway toolGateway, ToolRegistry toolRegistry, IChatClient chatClient, IPromptCatalog promptCatalog,
        IAssessmentOutputValidator outputValidator, IServiceCategoryCatalog categories, ISafetyPolicy safetyPolicy,
        TimeProvider timeProvider, IOptions<AssessmentOptions> options, IOptions<ApprovalOptions> approvalOptions)
    {
        _runRepository = runRepository;
        _db = db;
        _uow = uow;
        _toolGateway = toolGateway;
        _toolRegistry = toolRegistry;
        _chatClient = chatClient;
        _promptCatalog = promptCatalog;
        _outputValidator = outputValidator;
        _categories = categories;
        _safetyPolicy = safetyPolicy;
        _timeProvider = timeProvider;
        _options = options.Value;
        _approvalOptions = approvalOptions.Value;
    }

    public async Task<AssessmentExecutionOutcome> ExecuteAsync(long runId, string executorId, CancellationToken ct)
    {
        var run = await _runRepository.GetForExecutionAsync(runId, ct);
        if (run is null) return AssessmentExecutionOutcome.Skipped;

        // mi/05: the approval and reconciliation phases are entirely different work (no model call, no step
        // loop) — dispatch to them before anything below, which is assessment-phase-only.
        if (run.Status == AgentRunStatus.AwaitingApproval)
            return await ExecuteApprovalAsync(run, executorId, ct);
        if (run.Status == AgentRunStatus.OutcomeUnknown)
            return await ExecuteReconciliationAsync(run, executorId, ct);

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        switch (run.Status)
        {
            case AgentRunStatus.Created:
                run.Start(executorId, utcNow, _options.Lease);
                break;
            case AgentRunStatus.Running:
                try
                {
                    run.AcquireLease(executorId, utcNow, _options.Lease);
                }
                catch (AgentRunRuleException ex) when (ex.Code == AgentRunRuleCodes.StepAlreadyOpen)
                {
                    // The previous executor disappeared mid-step (crash/restart) — Recover abandons/marks-
                    // unknown that open step before this executor takes the lease over.
                    run.Recover(executorId, utcNow, _options.Lease);
                }
                catch (AgentRunRuleException ex) when (ex.Code == AgentRunRuleCodes.LeaseHeldByAnother)
                {
                    // Another executor's lease is still active — this run is not touched.
                    return AssessmentExecutionOutcome.Skipped;
                }
                break;
            default:
                return AssessmentExecutionOutcome.Skipped; // AwaitingUserInput / terminal: not our turn.
        }
        await _uow.SaveChangesAsync();

        var input = await _db.AgentRunInputs.FirstOrDefaultAsync(x => x.AgentRunId == runId, ct);
        if (input is null)
        {
            await FailAsync(run, executorId, "input-missing", ct);
            return AssessmentExecutionOutcome.Failed;
        }

        var clarificationAlreadyAsked = input.ClarificationQuestionsJson is not null;

        // Decision 3 — deterministic first step: always get_vessel_context before the model, every segment
        // (the fetched payload is not cached across process boundaries, so a resumed/recovered segment re-fetches).
        ToolOutcome vesselOutcome;
        using (var vesselActivity = Source.StartActivity("AssessmentExecutor.Step", ActivityKind.Internal))
        {
            vesselActivity?.SetTag("step.kind", "tool-call");
            var vesselArgs = JsonSerializer.Serialize(new { vesselId = run.VesselId }, WireOptions);
            vesselOutcome = await _toolGateway.InvokeAsync(runId, executorId, "get_vessel_context", vesselArgs, ct);
            vesselActivity?.SetTag("step.status", vesselOutcome.Status.ToString());
            vesselActivity?.SetTag("step.result_code", vesselOutcome.ResultCode);
        }
        if (vesselOutcome.ResultCode == ToolResultCodes.NotFound)
        {
            await FailAsync(run, executorId, "vessel-not-found", ct);
            return AssessmentExecutionOutcome.Failed;
        }
        if (vesselOutcome.Status != ToolOutcomeStatus.Success)
        {
            // Should not happen in practice — we control the tool name/args and get_vessel_context is always
            // enabled — but a gateway-level rejection here is a real failure of a different kind than 404.
            await FailAsync(run, executorId, "tool-error", ct);
            return AssessmentExecutionOutcome.Failed;
        }
        var vesselContextJson = vesselOutcome.Payload!.Value.GetRawText();

        var repairAttempted = false;
        string? repairNote = null;

        while (true)
        {
            utcNow = _timeProvider.GetUtcNow().UtcDateTime;
            if (utcNow - run.StartedAt!.Value >= _options.Deadline)
            {
                await FailAsync(run, executorId, "deadline", ct);
                return AssessmentExecutionOutcome.Failed;
            }
            if (run.StepCount >= _options.MaxSteps)
            {
                await FailAsync(run, executorId, "step-limit", ct);
                return AssessmentExecutionOutcome.Failed;
            }

            using var stepActivity = Source.StartActivity("AssessmentExecutor.Step", ActivityKind.Internal);
            stepActivity?.SetTag("step.kind", "model-call");

            var categories = string.Join(", ", await _categories.GetValidCodesAsync(ct));
            var rendered = _promptCatalog.Render(AssessmentPrompts.Id, new Dictionary<string, string>
            {
                ["ownerText"] = input.ProblemTextRedacted,
                ["clarificationContext"] = BuildClarificationContext(input),
                ["vesselContext"] = vesselContextJson,
                ["categories"] = categories,
                ["repairNote"] = repairNote ?? string.Empty,
            });

            run.BeginModelCall(executorId, utcNow);
            await _uow.SaveChangesAsync();

            var chatOptions = BuildChatOptions(runId, run.OwnerUserId);
            ChatResponse response;
            try
            {
                response = await _chatClient.GetResponseAsync(
                    new[] { new ChatMessage(ChatRole.User, rendered.Text) }, chatOptions, ct);
            }
            catch (AiProviderNotConfiguredException)
            {
                stepActivity?.SetTag("step.status", "failed");
                stepActivity?.SetTag("step.result_code", "provider-not-configured");
                await FailAsync(run, executorId, "provider-not-configured", ct);
                return AssessmentExecutionOutcome.Failed;
            }
            catch (AiBudgetExceededException)
            {
                stepActivity?.SetTag("step.status", "failed");
                stepActivity?.SetTag("step.result_code", "budget-exceeded");
                await FailAsync(run, executorId, "budget-exceeded", ct);
                return AssessmentExecutionOutcome.Failed;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                stepActivity?.SetTag("step.status", "failed");
                stepActivity?.SetTag("step.result_code", "model-error");
                await FailAsync(run, executorId, "model-error", ct);
                return AssessmentExecutionOutcome.Failed;
            }

            var functionCalls = response.Messages.SelectMany(m => m.Contents.OfType<FunctionCallContent>()).ToList();
            if (functionCalls.Count > 0)
            {
                stepActivity?.SetTag("step.status", "ok");
                stepActivity?.SetTag("step.result_code", "tool-call");
                run.CompleteStep(executorId, utcNow, succeeded: true, resultCode: "tool-call");
                await _uow.SaveChangesAsync();

                foreach (var call in functionCalls)
                {
                    var argsJson = JsonSerializer.Serialize(call.Arguments, WireOptions);
                    var outcome = await _toolGateway.InvokeAsync(runId, executorId, call.Name, argsJson, ct);
                    _ = outcome; // Model-requested tool calls beyond the deterministic first step are rejected
                                 // by the gateway itself (no tool above Read is enabled) — nothing more to do
                                 // with the outcome here; the next loop iteration re-renders the prompt, which
                                 // still reflects the single, already-fetched vessel context.
                }
                continue;
            }

            var parsed = TryParseOutput(response.Text);
            var validation = await ValidateAsync(parsed, clarificationAlreadyAsked, ct);

            run.CompleteStep(executorId, utcNow, validation.IsValid, validation.IsValid ? "ok" : validation.ErrorCode);
            await _uow.SaveChangesAsync();

            stepActivity?.SetTag("step.status", validation.IsValid ? "ok" : "invalid");
            stepActivity?.SetTag("step.result_code", validation.IsValid ? "ok" : validation.ErrorCode);

            if (!validation.IsValid)
            {
                if (repairAttempted)
                {
                    await FailAsync(run, executorId, "invalid-output", ct);
                    return AssessmentExecutionOutcome.Failed;
                }
                repairAttempted = true;
                repairNote = $"Your previous response was invalid ({validation.ErrorMessage}). " +
                             "Produce ONLY the corrected JSON, following the schema exactly.";
                continue;
            }

            // Decision 10: the model's own reported language corrects the "auto" placeholder (or confirms a
            // caller-given one) before anything else reads input.Language.
            if (!string.Equals(input.Language, parsed!.Language, StringComparison.Ordinal))
                input.SetLanguage(parsed.Language);

            if (parsed.Status == AssessmentOutputStatus.NeedsClarification)
            {
                stepActivity?.SetTag("step.result_code", "needs-clarification");
                input.SetClarificationQuestions(JsonSerializer.Serialize(parsed.Questions, WireOptions));
                run.RequestUserInput(executorId, utcNow);
                await _uow.SaveChangesAsync();
                return AssessmentExecutionOutcome.AwaitingUserInput;
            }

            await PersistAssessmentAsync(run, input, parsed, vesselContextJson, response.ModelId ?? string.Empty, utcNow, ct);
            // mi/05 decision 1: the assessment itself succeeded, but the run waits for the owner's approval
            // before any side effect — Succeeded is reached later, only after an approved SR create.
            run.RequestApproval(executorId, utcNow, utcNow + _approvalOptions.Window);
            await _uow.SaveChangesAsync();
            return AssessmentExecutionOutcome.AwaitingApproval;
        }
    }

    /// <summary>mi/05 decision 8: drives the approved action for a run whose owner has approved (an Active
    /// grant exists). No grant yet (owner hasn't approved) → <see cref="AssessmentExecutionOutcome.Skipped"/>,
    /// the run is left untouched.</summary>
    private async Task<AssessmentExecutionOutcome> ExecuteApprovalAsync(
        AgentRunEntity run, string executorId, CancellationToken ct)
    {
        var grant = await _db.ApprovalGrants
            .FirstOrDefaultAsync(x => x.RunId == run.Id && x.Status == ApprovalGrantStatus.Active, ct);
        if (grant is null) return AssessmentExecutionOutcome.Skipped;

        var outcome = await _toolGateway.InvokeApprovedAsync(run.Id, executorId, grant.Id, _approvalOptions.ActionLease, ct);
        return await ApplyApprovedActionOutcomeAsync(run, executorId, outcome, ct);
    }

    /// <summary>mi/05 decision 9: reconciliation — the run's own lease having expired is what makes it eligible
    /// (the recovery sweep already filters on that via <c>GetRecoverableIdsAsync</c>, which includes
    /// <c>OutcomeUnknown</c>). Replays the same frozen request at most <c>MaxReconciliationAttempts</c> times,
    /// with the run's own lease scaled per attempt as back-off; still unknown after the cap escalates to
    /// <c>NeedsAttention</c> without a further replay.</summary>
    private async Task<AssessmentExecutionOutcome> ExecuteReconciliationAsync(
        AgentRunEntity run, string executorId, CancellationToken ct)
    {
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var backOffLease = TimeSpan.FromTicks(_approvalOptions.ActionLease.Ticks * (1L << run.ReconciliationAttempts));
        try
        {
            run.AcquireLease(executorId, utcNow, backOffLease);
        }
        catch (AgentRunRuleException ex) when (ex.Code == AgentRunRuleCodes.StepAlreadyOpen)
        {
            run.Recover(executorId, utcNow, backOffLease);
        }
        catch (AgentRunRuleException ex) when (ex.Code == AgentRunRuleCodes.LeaseHeldByAnother)
        {
            return AssessmentExecutionOutcome.Skipped;
        }
        await _uow.SaveChangesAsync();

        run.IncrementReconciliationAttempt(executorId, _timeProvider.GetUtcNow().UtcDateTime);
        await _uow.SaveChangesAsync();

        var outcome = await _toolGateway.ReplayApprovedAsync(run.Id, executorId, ct);

        // Decision 9 — "still unknown after 3 attempts" is evaluated against THIS attempt's own result: escalate
        // in the same call that exhausts the cap, not on some later 4th invocation.
        var stillUnknown = outcome.ResultCode is ToolResultCodes.SrUnavailable or ToolResultCodes.ToolTimeout or ToolResultCodes.ToolError;
        if (stillUnknown && run.ReconciliationAttempts >= _approvalOptions.MaxReconciliationAttempts)
        {
            run.EscalateUnknownOutcome(executorId, _timeProvider.GetUtcNow().UtcDateTime, "sr-create-unresolved");
            await _uow.SaveChangesAsync();
            return AssessmentExecutionOutcome.NeedsAttention;
        }

        return await ApplyApprovedActionOutcomeAsync(run, executorId, outcome, ct);
    }

    /// <summary>Shared outcome mapping for both the primary approval path and reconciliation replay (mi/05
    /// decisions 8, 9) — the final Succeed/RequestApproval/Fail call the gateway itself never makes.</summary>
    private async Task<AssessmentExecutionOutcome> ApplyApprovedActionOutcomeAsync(
        AgentRunEntity run, string executorId, ToolOutcome outcome, CancellationToken ct)
    {
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;

        if (outcome.ResultCode == ToolResultCodes.Ok)
        {
            var assessment = await _db.Assessments.FirstOrDefaultAsync(x => x.RunId == run.Id, ct)
                ?? throw new InvalidOperationException($"Run {run.Id} has no assessment row.");
            var created = JsonSerializer.Deserialize<CreateMarineIntelligenceServiceRequestRemoteCallResponse>(
                outcome.Payload!.Value.GetRawText(), WireOptions)!;
            assessment.SetServiceRequestId(created.ServiceRequestId);
            assessment.SetLastActionError(null);

            var example = await _db.AssessmentExamples.FirstOrDefaultAsync(x => x.AssessmentId == assessment.Id, ct);
            example?.SetServiceRequestId(created.ServiceRequestId);

            run.Succeed(executorId, utcNow);
            await _uow.SaveChangesAsync();
            return AssessmentExecutionOutcome.Succeeded;
        }

        if (outcome.ResultCode is ToolResultCodes.SrValidationFailed or ToolResultCodes.SrCallerUnauthorized)
        {
            // Decisions 8/9: a definite but fixable failure — the owner edits (if needed) and approves again.
            var assessment = await _db.Assessments.FirstOrDefaultAsync(x => x.RunId == run.Id, ct)
                ?? throw new InvalidOperationException($"Run {run.Id} has no assessment row.");
            assessment.SetLastActionError(outcome.ResultCode);
            run.RequestApproval(executorId, utcNow, utcNow + _approvalOptions.Window);
            await _uow.SaveChangesAsync();
            return AssessmentExecutionOutcome.AwaitingApproval;
        }

        if (outcome.ResultCode == ToolResultCodes.SrVesselNotOwned)
        {
            // Not fixable by editing the proposal — the vessel itself is no longer owned by this owner.
            run.Fail(executorId, utcNow, ToolResultCodes.SrVesselNotOwned);
            await _uow.SaveChangesAsync();
            return AssessmentExecutionOutcome.Failed;
        }

        if (outcome.ResultCode == ToolResultCodes.GrantMismatch)
        {
            // The gateway already revoked the stale grant and audited the attempt; the run never left
            // AwaitingApproval. Surface the code so the owner understands why nothing happened.
            var assessment = await _db.Assessments.FirstOrDefaultAsync(x => x.RunId == run.Id, ct);
            if (assessment is not null)
            {
                assessment.SetLastActionError(ToolResultCodes.GrantMismatch);
                await _uow.SaveChangesAsync();
            }
            return AssessmentExecutionOutcome.AwaitingApproval;
        }

        // SrUnavailable / ToolTimeout / ToolError — the gateway has already called MarkOutcomeUnknown (primary
        // path) or left the run exactly as it was (reconciliation, still unresolved); nothing more to do here.
        return AssessmentExecutionOutcome.OutcomeUnknown;
    }

    private async Task<AssessmentOutputValidationResult> ValidateAsync(
        AssessmentOutput? parsed, bool clarificationAlreadyAsked, CancellationToken ct)
    {
        var result = await _outputValidator.ValidateAsync(parsed, ct);
        if (!result.IsValid) return result;

        // Decision 4 — at most one clarification round: a second request is invalid output, not a valid pause.
        if (parsed!.Status == AssessmentOutputStatus.NeedsClarification && clarificationAlreadyAsked)
            return AssessmentOutputValidationResult.Invalid(
                "invalid-output", "A clarification round already happened; the model asked again.");

        return result;
    }

    private ChatOptions BuildChatOptions(long runId, long ownerUserId)
    {
        var schema = AIJsonUtilities.CreateJsonSchema(typeof(AssessmentOutput));
        var options = new ChatOptions
        {
            Tools = _toolRegistry.GetDeclarations().Cast<AITool>().ToList(),
            ResponseFormat = ChatResponseFormat.ForJsonSchema(schema),
        };
        var callContext = new AiCallContext(
            new AiUsageScope(UserId: ownerUserId, RunId: runId.ToString(), Feature: "assessment"),
            PromptId: AssessmentPrompts.Id, PromptVersion: AssessmentPrompts.Version, CorrelationId: runId.ToString());
        return callContext.ApplyTo(options);
    }

    private static string BuildClarificationContext(AgentRunInputEntity input)
    {
        if (input.ClarificationQuestionsJson is null || input.ClarificationAnswersRedactedJson is null)
            return string.Empty;

        var questions = JsonSerializer.Deserialize<List<string>>(input.ClarificationQuestionsJson, WireOptions) ?? new();
        var answers = JsonSerializer.Deserialize<List<string>>(input.ClarificationAnswersRedactedJson, WireOptions) ?? new();

        var sb = new StringBuilder();
        sb.AppendLine("You already asked one round of clarifying questions. Here they are with the owner's answers:");
        for (var i = 0; i < questions.Count; i++)
        {
            sb.AppendLine($"Q{i + 1}: {questions[i]}");
            sb.AppendLine($"A{i + 1}: {(i < answers.Count ? answers[i] : "(no answer given)")}");
        }
        sb.AppendLine("Do not ask another clarifying question — use status \"assessment\" now.");
        return sb.ToString();
    }

    private static AssessmentOutput? TryParseOutput(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText)) return null;
        try
        {
            return JsonSerializer.Deserialize<AssessmentOutput>(rawText, WireOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task PersistAssessmentAsync(
        AgentRunEntity run, AgentRunInputEntity input, AssessmentOutput output, string vesselContextJson,
        string modelId, DateTime utcNow, CancellationToken ct)
    {
        // Decision 7 — safety is not the model's call alone: a configured keyword in the owner's text (or
        // clarification answers) or urgency "Emergency" forces danger + server-side safety text, regardless of
        // what the model's own safety.level said.
        var clarificationAnswersText = input.ClarificationAnswersRedactedJson is null
            ? string.Empty
            : string.Join(" ", JsonSerializer.Deserialize<List<string>>(input.ClarificationAnswersRedactedJson, WireOptions) ?? new());
        var forcedDanger =
            _safetyPolicy.ForcesDanger(input.ProblemTextRedacted, input.Language) ||
            _safetyPolicy.ForcesDanger(clarificationAnswersText, input.Language) ||
            string.Equals(output.Urgency, "Emergency", StringComparison.Ordinal);

        var finalOutput = forcedDanger
            ? output with { Safety = new AssessmentSafety(AssessmentSafetyLevelCode.Danger, _safetyPolicy.GetSafetyText(input.Language)) }
            : output;
        var safetyLevel = finalOutput.Safety!.Level switch
        {
            AssessmentSafetyLevelCode.Danger => AssessmentSafetyLevel.Danger,
            AssessmentSafetyLevelCode.Caution => AssessmentSafetyLevel.Caution,
            _ => AssessmentSafetyLevel.None,
        };
        var outputJson = JsonSerializer.Serialize(finalOutput, WireOptions);

        var proposal = AssessmentProposal.Create(
            finalOutput.Proposal!.Title, finalOutput.Proposal.Description, finalOutput.Proposal.ServiceCategoryCode,
            Enum.Parse<AssessmentPriority>(finalOutput.Proposal.Priority),
            finalOutput.Proposal.LocationCityCode, finalOutput.Proposal.LocationMarinaName);

        var assessment = AssessmentEntity.Create(
            run.Id, run.OwnerUserId, run.VesselId, input.Language, input.ProblemTextRedacted,
            input.ClarificationQuestionsJson, input.ClarificationAnswersRedactedJson,
            outputJson, modelId, AssessmentPrompts.Id, AssessmentPrompts.Version, safetyLevel, proposal, utcNow);

        _db.Assessments.Add(assessment);
        await _uow.SaveChangesAsync();

        var consent = await _db.AiTrainingConsents.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == run.OwnerUserId, ct);
        if (consent is { Granted: true })
        {
            var example = AssessmentExampleEntity.Create(
                assessment.Id, run.OwnerUserId, input.Language, AssessmentExampleChannel.Text,
                input.ProblemTextRedacted, vesselContextJson, outputJson, modelId,
                AssessmentPrompts.Version, consent.ConsentTextVersion!, utcNow);
            _db.AssessmentExamples.Add(example);
            await _uow.SaveChangesAsync();
        }
    }

    private async Task FailAsync(AgentRunEntity run, string executorId, string code, CancellationToken ct)
    {
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        run.Fail(executorId, utcNow, code);
        await _uow.SaveChangesAsync();
    }
}
