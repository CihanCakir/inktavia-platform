using System.Security.Claims;
using Aizen.Core.CQRS.Abstraction;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.MarineIntelligence.Abstraction.Request.Assessment;
using Aizen.Modules.MarineIntelligence.Abstraction.Request.Consent;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Approval.ApproveProposal;
using Aizen.Modules.MarineIntelligence.Application.Commands.Approval.RejectProposal;
using Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.AnswerClarification;
using Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.EditProposal;
using Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.StartAssessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Consent.SetAiConsent;
using Aizen.Modules.MarineIntelligence.Application.Query.Assessment.GetAssessment;
using Aizen.Modules.MarineIntelligence.Application.Query.Consent.GetAiConsent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aizen.Modules.MarineIntelligence.Controllers;

/// <summary>
/// marine-intelligence/04 — owner-facing assessment endpoints. Same BFF-asserted-user convention used across the
/// codebase (e.g. Vessel's <c>VesselController.CurrentUserId</c>): <see cref="IAizenInfoAccessor"/> is populated
/// by the trusted-BFF assertion for mobile BFF calls, with a NameIdentifier-claim fallback for a direct user
/// token. Not-owned and not-existing runs both resolve to 404 — no public-id (Guid) convention exists in this
/// repo for this kind of resource (every comparable owner-facing endpoint — ServiceRequest, Vessel — exposes
/// the plain long id).
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/marineintelligence/owner")]
[Tags("MarineIntelligence Owner")]
public sealed class OwnerAssessmentController : ControllerBase
{
    private readonly IAizenCQRSProcessor _cqrs;
    private readonly IAizenInfoAccessor _info;

    public OwnerAssessmentController(IAizenCQRSProcessor cqrs, IAizenInfoAccessor info)
    {
        _cqrs = cqrs;
        _info = info;
    }

    private long CurrentUserId
    {
        get
        {
            var fromInfo = _info.UserInfoAccessor.UserInfo.UserId;
            if (fromInfo > 0) return fromInfo;
            return long.TryParse(HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
        }
    }

    /// <summary>202: the run was created and enqueued; poll GET assessments/{runId}.</summary>
    [HttpPost("assessments")]
    public async Task<IActionResult> StartAssessment([FromBody] StartAssessmentRequest request, CancellationToken ct)
    {
        var result = await _cqrs.ProcessAsync<StartAssessmentResponse>(
            new StartAssessmentCommand(CurrentUserId, request.VesselId, request.ProblemText, request.Language), ct);
        return Accepted(new { runId = result!.RunId });
    }

    [HttpGet("assessments/{runId:long}")]
    public async Task<IActionResult> GetAssessment(long runId, CancellationToken ct)
    {
        var result = await _cqrs.ProcessAsync<GetAssessmentResponse>(new GetAssessmentQuery(CurrentUserId, runId), ct);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>202: the answers were recorded and the run re-enqueued. 409 when the run is not currently
    /// awaiting clarification.</summary>
    [HttpPost("assessments/{runId:long}/answers")]
    public async Task<IActionResult> AnswerClarification(
        long runId, [FromBody] AnswerClarificationRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync<AnswerClarificationResponse>(
                new AnswerClarificationCommand(CurrentUserId, runId, request.Answers), ct);
            return result is null ? NotFound() : Accepted(new { runId = result.RunId });
        }
        catch (InvalidAssessmentRunStateException e)
        {
            return Conflict(new { code = e.Code, message = e.Message });
        }
    }

    /// <summary>409 when the run has not succeeded yet (no proposal to edit).</summary>
    [HttpPut("assessments/{runId:long}/proposal")]
    public async Task<IActionResult> EditProposal(long runId, [FromBody] EditProposalRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync<EditProposalResponse>(
                new EditProposalCommand(
                    CurrentUserId, runId, request.Title, request.Description, request.ServiceCategoryCode,
                    request.Priority, request.LocationCityCode, request.LocationMarinaName),
                ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (InvalidAssessmentRunStateException e)
        {
            return Conflict(new { code = e.Code, message = e.Message });
        }
    }

    /// <summary>202: a grant was created and the run re-enqueued for the approved action. 409
    /// <c>run-not-awaiting-approval</c> when the run isn't currently waiting; 409 <c>proposal-changed</c> when
    /// the given version is stale; 409 <c>approval-already-pending</c> on a losing race with a concurrent
    /// approve.</summary>
    [HttpPost("assessments/{runId:long}/approve")]
    public async Task<IActionResult> ApproveProposal(
        long runId, [FromBody] ApproveProposalRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync<ApproveProposalResponse>(
                new ApproveProposalCommand(CurrentUserId, runId, request.ProposalVersion), ct);
            return result is null ? NotFound() : Accepted(new { runId = result.RunId });
        }
        catch (InvalidAssessmentRunStateException e)
        {
            return Conflict(new { code = e.Code, message = e.Message });
        }
    }

    /// <summary>200: the run was cancelled. 409 <c>run-not-awaiting-approval</c> when the run isn't currently
    /// waiting for a decision.</summary>
    [HttpPost("assessments/{runId:long}/reject")]
    public async Task<IActionResult> RejectProposal(long runId, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync<RejectProposalResponse>(
                new RejectProposalCommand(CurrentUserId, runId), ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (InvalidAssessmentRunStateException e)
        {
            return Conflict(new { code = e.Code, message = e.Message });
        }
    }

    [HttpGet("ai-consent")]
    public async Task<IActionResult> GetAiConsent(CancellationToken ct)
    {
        var result = await _cqrs.ProcessAsync<GetAiConsentResponse>(new GetAiConsentQuery(CurrentUserId), ct);
        return Ok(result);
    }

    [HttpPut("ai-consent")]
    public async Task<IActionResult> SetAiConsent([FromBody] SetAiConsentRequest request, CancellationToken ct)
    {
        var result = await _cqrs.ProcessAsync<SetAiConsentResponse>(
            new SetAiConsentCommand(CurrentUserId, request.Granted, request.ConsentTextVersion), ct);
        return Ok(result);
    }
}
