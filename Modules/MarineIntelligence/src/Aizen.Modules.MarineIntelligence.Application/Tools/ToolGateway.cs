using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aizen.Core.UnitOfWork.Abstraction;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>
/// The only way an agent run's tool calls actually execute (marine-intelligence/03). The model never calls a
/// tool directly — the agent loop (mi/04) always comes through <see cref="InvokeAsync"/>, which enforces, in
/// order: the run is running and leased by the caller; the tool is on the enabled allow-list; its action level
/// may run unattended; its arguments deserialize strictly against the tool's own typed record; and every
/// <c>VesselId</c> argument matches the run's own vessel. Only then does it record the attempt
/// (<c>AgentRunEntity.BeginToolCall</c>, hash-only — never the raw arguments) and actually run the tool, under a
/// timeout, closing the step with whatever result code came back.
///
/// marine-intelligence/05 adds <see cref="InvokeApprovedAsync"/> and <see cref="ReplayApprovedAsync"/>: the ONLY
/// way <c>create_service_request</c> ever runs, driven entirely by a consumed <see cref="ApprovalGrantEntity"/>,
/// never by model output.
/// </summary>
public sealed class ToolGateway
{
    private static readonly ActivitySource Source = new("Aizen.MarineIntelligence.Tools");
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);

    private static readonly JsonSerializerOptions DeserializeOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = true,
    };

    private readonly IAgentRunRepository _runRepository;
    private readonly ToolRegistry _registry;
    private readonly MarineIntelligenceDbContext _db;
    private readonly IAizenUnitOfWork<MarineIntelligenceDbContext> _uow;
    private readonly TimeProvider _timeProvider;

    public ToolGateway(
        IAgentRunRepository runRepository,
        ToolRegistry registry,
        MarineIntelligenceDbContext db,
        IAizenUnitOfWork<MarineIntelligenceDbContext> uow,
        TimeProvider timeProvider)
    {
        _runRepository = runRepository;
        _registry = registry;
        _db = db;
        _uow = uow;
        _timeProvider = timeProvider;
    }

    public async Task<ToolOutcome> InvokeAsync(
        long runId, string executorId, string toolName, string argumentsJson, CancellationToken ct)
    {
        using var activity = Source.StartActivity("ToolGateway.InvokeAsync", ActivityKind.Internal);
        activity?.SetTag("tool.name", toolName);

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var argumentsHash = CanonicalJsonHasher.ComputeHash(argumentsJson);

        // 1. load run; must be Running and leased by the caller. Nothing can be persisted here either way:
        // AgentRunEntity itself refuses any mutation outside that state, so there is no step to record into.
        var run = await _runRepository.GetForExecutionAsync(runId, ct);
        if (run is null || run.Status != AgentRunStatus.Running)
            return Finish(activity, Reject(ToolResultCodes.RunNotRunning));
        if (!string.Equals(run.LeaseOwner, executorId, StringComparison.Ordinal) ||
            run.LeaseExpiresAt is null || run.LeaseExpiresAt <= utcNow)
            return Finish(activity, Reject(ToolResultCodes.LeaseNotHeld));

        // 2. tool enabled?
        if (!_registry.TryGetEnabledTool(toolName, out var tool) || tool is null)
        {
            var outcome = await RejectAndPersistAsync(
                run, executorId, utcNow, toolName, "unknown", AgentActionLevel.Read, argumentsHash,
                ToolResultCodes.ToolNotAllowed);
            return Finish(activity, outcome);
        }
        activity?.SetTag("tool.version", tool.Version);
        activity?.SetTag("tool.level", tool.Level.ToString());

        // 3. level policy. Financial is always forbidden; anything above Prepare needs an approval this gateway
        // does not grant through the model-facing path (mi/05 — only InvokeApprovedAsync, driven by a grant,
        // can run an ExecuteLow tool). mi/05 decision 10: every rejected attempt is audited, not silently
        // dropped — mi/03 deviation 1.
        if (tool.Level == AgentActionLevel.Financial)
        {
            run.RecordRejectedToolCall(
                executorId, utcNow, new AgentToolCall(toolName, tool.Version, tool.Level, argumentsHash),
                ToolResultCodes.FinancialForbidden);
            await _uow.SaveChangesAsync();
            return Finish(activity, Reject(ToolResultCodes.FinancialForbidden));
        }
        if (tool.Level > AgentActionLevel.Prepare)
        {
            run.RecordRejectedToolCall(
                executorId, utcNow, new AgentToolCall(toolName, tool.Version, tool.Level, argumentsHash),
                ToolResultCodes.ApprovalRequired);
            await _uow.SaveChangesAsync();
            return Finish(activity, Reject(ToolResultCodes.ApprovalRequired));
        }

        // 4. strict deserialize: unknown members disallowed, required members enforced (see each tool's
        // argument record), case-insensitive so the model's camelCase JSON still matches the C# property names
        // AIJsonUtilities declared the schema under.
        object arguments;
        try
        {
            arguments = JsonSerializer.Deserialize(argumentsJson, tool.ArgumentsType, DeserializeOptions)
                ?? throw new JsonException("Arguments deserialized to null.");
        }
        catch (JsonException)
        {
            var outcome = await RejectAndPersistAsync(
                run, executorId, utcNow, toolName, tool.Version, tool.Level, argumentsHash,
                ToolResultCodes.InvalidArguments);
            return Finish(activity, outcome);
        }

        // 5. scope check: every VesselId argument must name the run's own vessel.
        if (!VesselScopeMatches(arguments, run.VesselId))
        {
            var outcome = await RejectAndPersistAsync(
                run, executorId, utcNow, toolName, tool.Version, tool.Level, argumentsHash,
                ToolResultCodes.ScopeMismatch);
            return Finish(activity, outcome);
        }

        // 6. record the attempt — hash only, never the raw arguments — and persist before calling out.
        run.BeginToolCall(executorId, utcNow, new AgentToolCall(toolName, tool.Version, tool.Level, argumentsHash));
        await _uow.SaveChangesAsync();

        // 7. execute with a timeout that is the tool's own, not the caller's cancellation.
        var context = new ToolExecutionContext(
            runId, run.OwnerUserId, run.VesselId, activity?.TraceId.ToString() ?? Guid.NewGuid().ToString());

        ToolOutcome result;
        using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            timeoutCts.CancelAfter(tool.Timeout);
            try
            {
                result = await tool.ExecuteAsync(context, arguments, timeoutCts.Token);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw; // the caller's own cancellation, not this gateway's timeout — propagate as-is.
            }
            catch (OperationCanceledException)
            {
                result = new ToolOutcome(ToolOutcomeStatus.Error, ToolResultCodes.ToolTimeout, null);
            }
            catch (Exception)
            {
                result = new ToolOutcome(ToolOutcomeStatus.Error, ToolResultCodes.ToolError, null);
            }
        }

        // 8. close the step and return.
        run.CompleteStep(executorId, utcNow, result.Status == ToolOutcomeStatus.Success, result.ResultCode);
        await _uow.SaveChangesAsync();

        return Finish(activity, result);
    }

    /// <summary>
    /// marine-intelligence/05, decision 4: the ONLY way <c>create_service_request</c> ever runs. Builds the
    /// arguments from the stored, owner-approved proposal + run — never from model output — recomputes the
    /// canonical hash and refuses (<c>grant-mismatch</c>, audited, the stale grant revoked) if it differs from
    /// what the grant recorded at approval time. On a hash match: consumes the grant and opens the approved
    /// action in the SAME transaction (<c>AgentRunEntity.BeginApprovedAction</c> + <c>ApprovalGrantEntity.Consume</c>
    /// + one <c>SaveChanges</c>), executes the call under the tool's own timeout, and closes the step —
    /// <c>CompleteApprovedAction</c> for a definite result, <c>MarkOutcomeUnknown</c> for a timeout/5xx/network
    /// error. The caller (the executor) makes the subsequent Succeed/RequestApproval/Fail call based on the
    /// returned <see cref="ToolOutcome.ResultCode"/> — this method never does.
    /// </summary>
    public async Task<ToolOutcome> InvokeApprovedAsync(
        long runId, string executorId, long grantId, TimeSpan actionLease, CancellationToken ct)
    {
        using var activity = Source.StartActivity("ToolGateway.InvokeApprovedAsync", ActivityKind.Internal);

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var run = await _runRepository.GetForExecutionAsync(runId, ct);
        if (run is null) return Finish(activity, Reject(ToolResultCodes.RunNotRunning));

        var grant = await _db.ApprovalGrants.FirstOrDefaultAsync(x => x.Id == grantId, ct);
        if (grant is null || grant.RunId != runId || grant.Status != ApprovalGrantStatus.Active)
            return Finish(activity, Reject(ToolResultCodes.GrantMismatch));

        var assessment = await _db.Assessments.FirstOrDefaultAsync(x => x.RunId == runId, ct)
            ?? throw new InvalidOperationException($"Run {runId} has no assessment row.");

        var recomputedHash = CanonicalJsonHasher.ComputeHash(JsonSerializer.Serialize(
            CreateServiceRequestTool.BuildHashableContent(assessment.Proposal, run.OwnerUserId, run.VesselId),
            WireOptions));

        var call = new AgentToolCall(grant.ToolName, grant.ToolVersion, grant.ActionLevel, recomputedHash, grant.IdempotencyKey.ToString());

        if (!string.Equals(recomputedHash, grant.ArgumentsHash, StringComparison.Ordinal))
        {
            // The proposal changed after the grant was created (EditProposal should already prevent this while
            // a grant locks it — this is the defence-in-depth backstop). The stale grant is revoked so the
            // owner can edit and approve again without hitting the one-Active-grant-per-run index.
            grant.Revoke();
            run.RecordRejectedToolCall(executorId, utcNow, call, ToolResultCodes.GrantMismatch);
            await _uow.SaveChangesAsync();
            return Finish(activity, Reject(ToolResultCodes.GrantMismatch));
        }

        if (!_registry.TryGetApprovedTool(grant.ToolName, out var tool) || tool is null)
            throw new InvalidOperationException($"Approved tool '{grant.ToolName}' is not registered.");

        run.BeginApprovedAction(executorId, utcNow, actionLease, call, grant.Id);
        grant.Consume(utcNow);
        await _uow.SaveChangesAsync(); // one SaveChanges — run + grant mutate in the same transaction (decision 3/5).

        var arguments = CreateServiceRequestTool.BuildArguments(
            assessment.Proposal, run.OwnerUserId, run.VesselId, grant.IdempotencyKey, runId);

        var context = new ToolExecutionContext(
            runId, run.OwnerUserId, run.VesselId, activity?.TraceId.ToString() ?? Guid.NewGuid().ToString());

        ToolOutcome result;
        using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            timeoutCts.CancelAfter(tool.Timeout);
            try
            {
                result = await tool.ExecuteAsync(context, arguments, timeoutCts.Token);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                result = new ToolOutcome(ToolOutcomeStatus.Error, ToolResultCodes.ToolTimeout, null);
            }
            catch (Exception)
            {
                result = new ToolOutcome(ToolOutcomeStatus.Error, ToolResultCodes.ToolError, null);
            }
        }

        utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        if (IsUnknownOutcome(result.ResultCode))
        {
            run.MarkOutcomeUnknown(executorId, utcNow, result.ResultCode);
            await _uow.SaveChangesAsync();
            return Finish(activity, result);
        }

        var succeeded = result.ResultCode == ToolResultCodes.Ok;
        run.CompleteApprovedAction(executorId, utcNow, succeeded, result.ResultCode);
        grant.SetOutcome(succeeded);
        await _uow.SaveChangesAsync();

        return Finish(activity, result);
    }

    /// <summary>
    /// Reconciliation replay (decision 9): re-sends the SAME frozen request with the SAME idempotency key for a
    /// run that is <c>OutcomeUnknown</c>, using the already-<c>Consumed</c> grant from the original attempt — no
    /// new grant, no new hash check (the proposal is frozen once a grant exists). A definite result resolves the
    /// outcome (<c>ResolveUnknownOutcome</c>); still unknown leaves the run exactly as it was for the next sweep
    /// cycle or escalation — the caller (the sweep) decides which, based on the attempt count.
    /// </summary>
    public async Task<ToolOutcome> ReplayApprovedAsync(long runId, string executorId, CancellationToken ct)
    {
        using var activity = Source.StartActivity("ToolGateway.ReplayApprovedAsync", ActivityKind.Internal);

        var run = await _runRepository.GetForExecutionAsync(runId, ct);
        if (run is null) return Finish(activity, Reject(ToolResultCodes.RunNotRunning));

        var grant = await _db.ApprovalGrants
            .Where(x => x.RunId == runId && x.Status == ApprovalGrantStatus.Consumed && x.Outcome == null)
            .OrderByDescending(x => x.Id)
            .FirstOrDefaultAsync(ct);
        if (grant is null)
            throw new InvalidOperationException($"Run {runId} is OutcomeUnknown but has no unresolved Consumed grant.");

        var assessment = await _db.Assessments.FirstOrDefaultAsync(x => x.RunId == runId, ct)
            ?? throw new InvalidOperationException($"Run {runId} has no assessment row.");

        if (!_registry.TryGetApprovedTool(grant.ToolName, out var tool) || tool is null)
            throw new InvalidOperationException($"Approved tool '{grant.ToolName}' is not registered.");

        var arguments = CreateServiceRequestTool.BuildArguments(
            assessment.Proposal, run.OwnerUserId, run.VesselId, grant.IdempotencyKey, runId);

        var context = new ToolExecutionContext(
            runId, run.OwnerUserId, run.VesselId, activity?.TraceId.ToString() ?? Guid.NewGuid().ToString());

        ToolOutcome result;
        using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            timeoutCts.CancelAfter(tool.Timeout);
            try
            {
                result = await tool.ExecuteAsync(context, arguments, timeoutCts.Token);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                result = new ToolOutcome(ToolOutcomeStatus.Error, ToolResultCodes.ToolTimeout, null);
            }
            catch (Exception)
            {
                result = new ToolOutcome(ToolOutcomeStatus.Error, ToolResultCodes.ToolError, null);
            }
        }

        if (IsUnknownOutcome(result.ResultCode))
            return Finish(activity, result); // still unknown — nothing to resolve; the sweep decides what's next.

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var succeeded = result.ResultCode == ToolResultCodes.Ok;
        run.ResolveUnknownOutcome(executorId, utcNow, succeeded, result.ResultCode);
        grant.SetOutcome(succeeded);
        await _uow.SaveChangesAsync();

        return Finish(activity, result);
    }

    private static bool IsUnknownOutcome(string resultCode) =>
        resultCode is ToolResultCodes.SrUnavailable or ToolResultCodes.ToolTimeout or ToolResultCodes.ToolError;

    private async Task<ToolOutcome> RejectAndPersistAsync(
        AgentRunEntity run, string executorId, DateTime utcNow,
        string toolName, string toolVersion, AgentActionLevel level, string argumentsHash, string resultCode)
    {
        run.BeginToolCall(executorId, utcNow, new AgentToolCall(toolName, toolVersion, level, argumentsHash));
        run.CompleteStep(executorId, utcNow, succeeded: false, resultCode);
        await _uow.SaveChangesAsync();
        return new ToolOutcome(ToolOutcomeStatus.Rejected, resultCode, null);
    }

    private static ToolOutcome Reject(string resultCode) => new(ToolOutcomeStatus.Rejected, resultCode, null);

    private static ToolOutcome Finish(Activity? activity, ToolOutcome outcome)
    {
        activity?.SetTag("tool.result_code", outcome.ResultCode);
        return outcome;
    }

    /// <summary>Every public <c>VesselId</c> property on the deserialized arguments must equal the run's vessel.</summary>
    private static bool VesselScopeMatches(object arguments, long runVesselId)
    {
        var vesselIdProperties = arguments.GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => string.Equals(p.Name, "VesselId", StringComparison.Ordinal));

        foreach (var property in vesselIdProperties)
        {
            if (property.GetValue(arguments) is long vesselId && vesselId != runVesselId)
                return false;
        }
        return true;
    }
}
