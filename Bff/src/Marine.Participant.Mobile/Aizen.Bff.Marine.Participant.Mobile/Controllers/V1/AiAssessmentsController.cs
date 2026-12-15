using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Authorization;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Abstraction;
using Aizen.Core.Infrastructure.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Aizen.Bff.Marine.Participant.Mobile.Controllers.V1;

/// <summary>
/// bff-marine-mobile/01 — the owner mobile app's cost-free surface over MarineIntelligence's owner endpoints
/// (mi/04 + mi/05): start an AI assessment, poll it, answer the clarifying question, edit the proposal, approve
/// or reject it. Owner id is asserted server-side, never taken from the body or route.
///
/// MI's own controller returns raw, real status codes (404/409/429-the-BFF-adds) — this BFF's usual
/// <c>AizenBusinessException</c> funnel collapses everything to 400, so these actions catch
/// <see cref="MobileAiAssessmentException"/> and map it to the real status directly (investigate step 1;
/// mirrors AdminPanel's <c>CargoDryController</c>, the only existing real-status-code precedent in this BFF).
/// </summary>
[ApiController]
[Route("api/v1/mobile/ai-assessments")]
[Tags("Mobile - AI Assessments")]
[Authorize(Policy = ParticipantAuthorizationPolicies.ParticipantAuthenticated)]
public sealed class AiAssessmentsController : AizenWebApiController
{
    private readonly IAizenCQRSProcessor _cqrs;

    public AiAssessmentsController(IHttpContextAccessor httpContextAccessor, IAizenCQRSProcessor cqrs)
        : base(httpContextAccessor)
    {
        _cqrs = cqrs;
    }

    [HttpPost]
    [ProducesResponseType(typeof(MobileAiAssessmentStartDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AizenApiResponse<MobileAiAssessmentStartDto>>> Start(
        [FromBody] MobileStartAiAssessmentRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync(new StartMobileAiAssessmentCommand(request), ct);
            return Ok(SetResponse(result!));
        }
        catch (MobileAiAssessmentException e)
        {
            return StatusCode(e.HttpStatusCode, new { code = e.Code, message = e.Message });
        }
    }

    [HttpGet("{runId:long}")]
    [ProducesResponseType(typeof(MobileAiAssessmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AizenApiResponse<MobileAiAssessmentDto>>> Get(long runId, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync(new GetMobileAiAssessmentQuery(runId), ct);
            return Ok(SetResponse(result!));
        }
        catch (MobileAiAssessmentException e)
        {
            return StatusCode(e.HttpStatusCode, new { code = e.Code, message = e.Message });
        }
    }

    [HttpPost("{runId:long}/answers")]
    [ProducesResponseType(typeof(MobileAiAssessmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AizenApiResponse<MobileAiAssessmentDto>>> Answer(
        long runId, [FromBody] MobileAnswerAiAssessmentRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync(new AnswerMobileAiAssessmentCommand(runId, request), ct);
            return Ok(SetResponse(result!));
        }
        catch (MobileAiAssessmentException e)
        {
            return StatusCode(e.HttpStatusCode, new { code = e.Code, message = e.Message });
        }
    }

    [HttpPut("{runId:long}/proposal")]
    [ProducesResponseType(typeof(MobileAiAssessmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AizenApiResponse<MobileAiAssessmentDto>>> EditProposal(
        long runId, [FromBody] MobileEditAiProposalRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync(new EditMobileAiProposalCommand(runId, request), ct);
            return Ok(SetResponse(result!));
        }
        catch (MobileAiAssessmentException e)
        {
            return StatusCode(e.HttpStatusCode, new { code = e.Code, message = e.Message });
        }
    }

    [HttpPost("{runId:long}/approve")]
    [ProducesResponseType(typeof(MobileAiAssessmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AizenApiResponse<MobileAiAssessmentDto>>> Approve(
        long runId, [FromBody] MobileApproveAiProposalRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync(new ApproveMobileAiProposalCommand(runId, request), ct);
            return Ok(SetResponse(result!));
        }
        catch (MobileAiAssessmentException e)
        {
            return StatusCode(e.HttpStatusCode, new { code = e.Code, message = e.Message });
        }
    }

    [HttpPost("{runId:long}/reject")]
    [ProducesResponseType(typeof(MobileAiAssessmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AizenApiResponse<MobileAiAssessmentDto>>> Reject(long runId, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync(new RejectMobileAiProposalCommand(runId), ct);
            return Ok(SetResponse(result!));
        }
        catch (MobileAiAssessmentException e)
        {
            return StatusCode(e.HttpStatusCode, new { code = e.Code, message = e.Message });
        }
    }
}
