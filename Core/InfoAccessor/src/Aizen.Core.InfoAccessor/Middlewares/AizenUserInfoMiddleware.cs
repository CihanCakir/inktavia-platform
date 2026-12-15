using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Aizen.Core.InfoAccessor.Abstraction;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;

namespace Aizen.Core.InfoAccessor.Middlewares
{
    internal class AizenUserInfoMiddleware
    {
        private readonly RequestDelegate _next;

        public AizenUserInfoMiddleware(RequestDelegate next)
        {
            this._next = next;
        }

        public async Task Invoke(HttpContext httpContext)
        {
            var infoAccessor = (IAizenInfoAccessor)httpContext.RequestServices.GetRequiredService(typeof(IAizenInfoAccessor));

            if (infoAccessor.UserInfoAccessor.UserInfo != null)
            {
                await _next(httpContext);
                return;
            }

            var container = (IAizenInfoContainer)httpContext.RequestServices.GetRequiredService(typeof(IAizenInfoContainer));

            // Detect and register Keycloak/service-account token from Authorization header.
            AizenKeycloakTokenInfo keycloakTokenInfo = null;
            if (httpContext.Request.Headers.TryGetValue("Authorization", out var authHeader))
            {
                var authToken = authHeader.ToString().Replace("Bearer ", "");
                if (IsKeycloakClientToken(authToken, out keycloakTokenInfo))
                {
                    container.Set(keycloakTokenInfo);
                }
            }

            // The trusted-BFF identity assertion (shared-secret gated) is the only source of a user identity.
            // Without a valid assertion UserInfo stays empty.
            if (TryAcceptBffAssertion(httpContext, keycloakTokenInfo, out var assertedInfo, out var assertedProfileId))
            {
                container.Set(assertedInfo);
                if (keycloakTokenInfo != null && assertedProfileId.HasValue)
                {
                    keycloakTokenInfo.ProviderProfileId = assertedProfileId;
                    container.Set(keycloakTokenInfo);
                }
            }
            else
            {
                container.Set(new AizenUserInfo());
            }

            await _next(httpContext);
        }

        /// <summary>
        /// Returns true when <paramref name="token"/> is a Keycloak API/client credential token.
        /// Detection: valid JWT that does NOT carry the application-specific <c>UserId</c> claim.
        /// </summary>
        private static bool IsKeycloakClientToken(string token, out AizenKeycloakTokenInfo keycloakTokenInfo)
        {
            keycloakTokenInfo = null;

            var tokenHandler = new JwtSecurityTokenHandler();
            if (!tokenHandler.CanReadToken(token))
                return false;

            var jwtToken = tokenHandler.ReadToken(token) as JwtSecurityToken;
            if (jwtToken == null)
                return false;

            var hasUserId = jwtToken.Claims.Any(c => c.Type == "UserId");
            if (hasUserId)
                return false;

            keycloakTokenInfo = new AizenKeycloakTokenInfo
            {
                IsPresent = true,
                ClientId = ClaimVal(jwtToken, "azp"),
                Subject = ClaimVal(jwtToken, JwtRegisteredClaimNames.Sub),
                RawToken = token,
            };

            return true;
        }

        /// <summary>
        /// Accepts a trusted-BFF identity assertion: requires a Keycloak service-token caller AND a valid
        /// shared secret (X-Aizen-Bff-Assertion == BffAssertion:SharedSecret) from an allow-listed client. Then
        /// populates UserInfo from X-Aizen-User-Id (and the optional provider profile id). Disabled when the
        /// secret is unset.
        /// </summary>
        private static bool TryAcceptBffAssertion(
            HttpContext httpContext,
            AizenKeycloakTokenInfo keycloakTokenInfo,
            out AizenUserInfo userInfo,
            out long? providerProfileId)
        {
            userInfo = null;
            providerProfileId = null;

            // Must be a machine-to-machine Keycloak service-token caller.
            if (keycloakTokenInfo is null || !keycloakTokenInfo.IsPresent)
                return false;

            var cfg = (httpContext.RequestServices.GetService(typeof(IOptions<AizenBffAssertionOptions>))
                as IOptions<AizenBffAssertionOptions>)?.Value;
            if (cfg is null || string.IsNullOrWhiteSpace(cfg.SharedSecret))
                return false; // feature disabled by default

            var provided = httpContext.Request.Headers[AizenAuthHeaders.BffAssertion].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(provided) || !FixedTimeEquals(provided, cfg.SharedSecret))
                return false;

            // The allowlist is the ONLY thing that distinguishes the trusted BFF from any other holder of a
            // valid service-account token. Empty list = every service client may assert any user id. Fail
            // closed: no allowlist, no assertion. (Startup validation also refuses to boot in this state —
            // this is the second lock, for the case where options are supplied some other way.)
            var allow = cfg.AllowedClientIds;
            if (allow is not { Length: > 0 })
                return false;

            if (!allow.Contains(keycloakTokenInfo.ClientId, StringComparer.OrdinalIgnoreCase))
                return false;

            var uidRaw = httpContext.Request.Headers[AizenAuthHeaders.AssertedUserId].FirstOrDefault();
            if (!long.TryParse(uidRaw, out var uid) || uid <= 0)
                return false;

            if (long.TryParse(httpContext.Request.Headers[AizenAuthHeaders.AssertedProfileId].FirstOrDefault(), out var pid)
                && pid > 0)
                providerProfileId = pid;

            userInfo = new AizenUserInfo
            {
                UserId = uid,
                AccessToken = keycloakTokenInfo.RawToken ?? string.Empty,
                PhoneNumber = string.Empty,
                Roles = System.Array.Empty<string>()
            };
            return true;
        }

        private static bool FixedTimeEquals(string a, string b)
            => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

        static string ClaimVal(JwtSecurityToken t, params string[] types)
            => types.Select(tt => t.Claims.FirstOrDefault(c => c.Type == tt)?.Value)
                    .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
    }
}
