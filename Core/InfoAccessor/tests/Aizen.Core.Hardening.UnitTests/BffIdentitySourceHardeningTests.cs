using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.InfoAccessor.Extensions;
using Aizen.Core.InfoAccessor.Extensions.UserInfo;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Core.Hardening.UnitTests;

/// <summary>
/// The trusted-BFF assertion is the only source of a user identity. Runs the real user-info middleware and
/// claims transformation:
///   • a client-supplied identity token header never yields a user id or a role;
///   • a valid assertion (service token + shared secret + allow-listed client + user id) is honored;
///   • an incomplete or mismatching assertion leaves the user empty.
/// </summary>
public sealed class BffIdentitySourceHardeningTests
{
    private const string Secret = "test-shared-secret";
    private const string AllowedClient = "admin-panel-bff";
    private const string RetiredIdentityHeader = "X-Aizen-User-Token";

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Client_supplied_identity_token_header_yields_no_user_and_no_role(
        bool bearerPrefix, bool withServiceToken)
    {
        var observed = await InvokeAsync(headers =>
        {
            headers[RetiredIdentityHeader] = (bearerPrefix ? "Bearer " : string.Empty) + SelfIssuedUserToken();
            if (withServiceToken) headers["Authorization"] = "Bearer " + ServiceToken(AllowedClient);
        });

        ShouldBeAnonymous(observed);
    }

    [Fact]
    public async Task Client_supplied_identity_token_header_cannot_override_the_assertion()
    {
        var serviceToken = ServiceToken(AllowedClient);

        var observed = await InvokeAsync(headers =>
        {
            SetAssertion(headers, serviceToken, Secret, userId: "42");
            headers[RetiredIdentityHeader] = SelfIssuedUserToken();
        });

        observed.User.UserId.Should().Be(42);
        observed.User.AccessToken.Should().Be(serviceToken);
        (observed.User.Roles ?? Array.Empty<string>()).Should().BeEmpty();
        observed.Principal.IsInRole("Admin").Should().BeFalse();
    }

    [Fact]
    public async Task Valid_assertion_populates_user_and_provider_profile()
    {
        var serviceToken = ServiceToken(AllowedClient);

        var observed = await InvokeAsync(headers =>
        {
            SetAssertion(headers, serviceToken, Secret, userId: "42");
            headers[AizenAuthHeaders.AssertedProfileId] = "7";
        });

        observed.User.UserId.Should().Be(42);
        observed.User.AccessToken.Should().Be(serviceToken);
        observed.ServiceCaller.Should().NotBeNull();
        observed.ServiceCaller!.ClientId.Should().Be(AllowedClient);
        observed.ServiceCaller.ProviderProfileId.Should().Be(7);
    }

    [Theory]
    [InlineData("wrong-secret", AllowedClient, "42")]
    [InlineData(null, AllowedClient, "42")]
    [InlineData(Secret, "some-other-client", "42")]
    [InlineData(Secret, null, "42")] // no service token at all
    [InlineData(Secret, AllowedClient, null)]
    [InlineData(Secret, AllowedClient, "0")]
    [InlineData(Secret, AllowedClient, "abc")]
    public async Task Incomplete_or_mismatching_assertion_leaves_the_user_empty(
        string? secret, string? clientId, string? userId)
    {
        var observed = await InvokeAsync(headers =>
            SetAssertion(headers, clientId is null ? null : ServiceToken(clientId), secret, userId));

        ShouldBeAnonymous(observed);
    }

    // ── Harness ──────────────────────────────────────────────────────────────────────────────────────────

    private sealed record Observed(AizenUserInfo User, AizenKeycloakTokenInfo? ServiceCaller, ClaimsPrincipal Principal);

    private static async Task<Observed> InvokeAsync(Action<IHeaderDictionary> arrange)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ASPNETCORE_ENVIRONMENT"] = "Development",
                ["BffAssertion:SharedSecret"] = Secret,
                ["BffAssertion:AllowedClientIds:0"] = AllowedClient,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddAizenInfoAccessor(configuration);

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        Observed? observed = null;
        var app = new ApplicationBuilder(provider);
        app.UseUserInfoMiddleware();
        app.Run(async context =>
        {
            var accessor = context.RequestServices.GetRequiredService<IAizenInfoAccessor>();
            var transformation = context.RequestServices.GetRequiredService<IClaimsTransformation>();
            var principal = await transformation.TransformAsync(new ClaimsPrincipal(new ClaimsIdentity("Bearer")));

            observed = new Observed(
                accessor.UserInfoAccessor.UserInfo,
                accessor.KeycloakTokenInfoAccessor.KeycloakTokenInfo,
                principal);
        });

        var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        arrange(httpContext.Request.Headers);
        await app.Build()(httpContext);

        observed.Should().NotBeNull("the middleware must always call the next delegate");
        return observed!;
    }

    private static void ShouldBeAnonymous(Observed observed)
    {
        observed.User.Should().NotBeNull();
        observed.User.UserId.Should().Be(0);
        (observed.User.Roles ?? Array.Empty<string>()).Should().BeEmpty();
        observed.Principal.IsInRole("Admin").Should().BeFalse();
    }

    private static void SetAssertion(IHeaderDictionary headers, string? serviceToken, string? secret, string? userId)
    {
        if (serviceToken is not null) headers["Authorization"] = "Bearer " + serviceToken;
        if (secret is not null) headers[AizenAuthHeaders.BffAssertion] = secret;
        if (userId is not null) headers[AizenAuthHeaders.AssertedUserId] = userId;
    }

    private static string ServiceToken(string clientId) => UnsignedJwt(new Dictionary<string, object>
    {
        ["azp"] = clientId,
        ["sub"] = "service-account",
    });

    private static string SelfIssuedUserToken() => UnsignedJwt(new Dictionary<string, object>
    {
        ["UserId"] = "999",
        ["RefreshTokenExpire"] = "2999-01-01T00:00:00Z",
        [ClaimTypes.Role] = "Admin",
    });

    private static string UnsignedJwt(Dictionary<string, object> payload)
    {
        static string Encode(object value) => Convert
            .ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        return $"{Encode(new Dictionary<string, object> { ["alg"] = "none", ["typ"] = "JWT" })}.{Encode(payload)}.";
    }
}
