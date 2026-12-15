using Aizen.Core.InfoAccessor.Abstraction;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;

namespace Aizen.Core.InfoAccessor;

/// <summary>
/// Projects the roles carried on <see cref="AizenUserInfo"/> onto the active <see cref="ClaimsPrincipal"/>
/// after authentication completes. <see cref="AizenUserInfo"/> is populated by
/// <see cref="Middlewares.AizenUserInfoMiddleware"/> from the trusted-BFF assertion only; that assertion
/// carries no roles, so <c>[Authorize(Roles = ...)]</c> is decided by the claims of the validated token.
/// </summary>
internal sealed class AizenIdentityClaimsTransformation : IClaimsTransformation
{
    private readonly IAizenInfoAccessor _infoAccessor;

    public AizenIdentityClaimsTransformation(IAizenInfoAccessor infoAccessor)
    {
        _infoAccessor = infoAccessor;
    }

    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        var userInfo = _infoAccessor.UserInfoAccessor?.UserInfo;
        if (userInfo?.Roles?.Any() != true)
            return Task.FromResult(principal);

        var identity = new ClaimsIdentity(
            userInfo.Roles.Select(r => new Claim(ClaimTypes.Role, r)),
            "AizenIdentityToken");

        principal.AddIdentity(identity);
        return Task.FromResult(principal);
    }
}
