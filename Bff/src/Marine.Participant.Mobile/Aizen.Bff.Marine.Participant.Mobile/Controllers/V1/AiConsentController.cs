using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Authorization;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Abstraction;
using Aizen.Core.Infrastructure.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Aizen.Bff.Marine.Participant.Mobile.Controllers.V1;

/// <summary>bff-marine-mobile/01 decision 9 — AI-training consent, passthrough to MI.</summary>
[ApiController]
[Route("api/v1/mobile/ai-consent")]
[Tags("Mobile - AI Assessments")]
[Authorize(Policy = ParticipantAuthorizationPolicies.ParticipantAuthenticated)]
public sealed class AiConsentController : AizenWebApiController
{
    private readonly IAizenCQRSProcessor _cqrs;

    public AiConsentController(IHttpContextAccessor httpContextAccessor, IAizenCQRSProcessor cqrs)
        : base(httpContextAccessor)
    {
        _cqrs = cqrs;
    }

    [HttpGet]
    [ProducesResponseType(typeof(MobileAiConsentDto), StatusCodes.Status200OK)]
    public async Task<AizenApiResponse<MobileAiConsentDto>> Get(CancellationToken ct)
    {
        var result = await _cqrs.ProcessAsync(new GetMobileAiConsentQuery(), ct);
        return SetResponse(result!);
    }

    [HttpPut]
    [ProducesResponseType(typeof(MobileAiConsentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AizenApiResponse<MobileAiConsentDto>>> Set(
        [FromBody] MobileSetAiConsentRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _cqrs.ProcessAsync(new SetMobileAiConsentCommand(request), ct);
            return Ok(SetResponse(result!));
        }
        catch (MobileAiAssessmentException e)
        {
            return StatusCode(e.HttpStatusCode, new { code = e.Code, message = e.Message });
        }
    }
}
