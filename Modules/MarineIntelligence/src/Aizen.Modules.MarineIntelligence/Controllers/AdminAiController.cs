using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.MarineIntelligence.Ai;
using Aizen.Modules.MarineIntelligence.Application.Commands.AiSmoke;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aizen.Modules.MarineIntelligence.Controllers;

/// <summary>marine-intelligence/02 — confirms the provider, model id and gateway wiring without touching user data.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/marineintelligence/admin/ai")]
public sealed class AdminAiController : ControllerBase
{
    private readonly ISender _sender;
    private readonly SmokeRateLimiter _rateLimiter;
    private readonly IAizenInfoAccessor _info;

    public AdminAiController(ISender sender, SmokeRateLimiter rateLimiter, IAizenInfoAccessor info)
    {
        _sender = sender;
        _rateLimiter = rateLimiter;
        _info = info;
    }

    [HttpPost("smoke")]
    public async Task<IActionResult> Smoke(CancellationToken ct)
    {
        var adminUserId = _info.UserInfoAccessor.UserInfo.UserId;
        if (!_rateLimiter.TryAcquire(adminUserId))
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { message = "AI smoke check is limited to once per minute per admin." });

        try
        {
            var results = await _sender.Send(new SendAiSmokeCommand(), ct);
            return Ok(results);
        }
        catch (AiProviderNotConfiguredException e)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = e.Message });
        }
        catch (AiBudgetExceededException e)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests, new { message = e.Message });
        }
    }
}
