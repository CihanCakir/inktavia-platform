using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.MarineIntelligence.Ai;
using Aizen.Modules.MarineIntelligence.Application.Commands.AiSmoke;
using Aizen.Modules.MarineIntelligence.Controllers;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Aizen.Modules.MarineIntelligence.UnitTests;

/// <summary>
/// Hosts only <see cref="AdminAiController"/> behind a real authorization pipeline (no DB, no Mongo, no
/// RabbitMQ — the full module Program.cs needs all three at startup, which a unit test must not depend on).
/// </summary>
public class AdminAiControllerHostTests : IAsyncDisposable
{
    private WebApplication? _app;

    [Fact]
    public async Task Smoke_Returns403_ForNonAdmin()
    {
        var client = await StartAsync(isAdmin: false, sender: Substitute.For<ISender>());

        var response = await client.PostAsync("/api/v1/marineintelligence/admin/ai/smoke", null);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Smoke_Returns200_ForAdmin_WithThreeResults()
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SendAiSmokeCommand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<AiSmokeResultDto>>(new[]
            {
                new AiSmokeResultDto("tr", "claude-haiku-5-5", 120, 10, 2, 0.000012m, "Succeeded", Guid.NewGuid()),
                new AiSmokeResultDto("en", "claude-haiku-5-5", 110, 10, 2, 0.000012m, "Succeeded", Guid.NewGuid()),
                new AiSmokeResultDto("ar", "claude-haiku-5-5", 130, 10, 2, 0.000012m, "Succeeded", Guid.NewGuid()),
            }));
        var client = await StartAsync(isAdmin: true, sender: sender);

        var response = await client.PostAsync("/api/v1/marineintelligence/admin/ai/smoke", null);
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Contain("\"tr\"").And.Contain("\"en\"").And.Contain("\"ar\"");
    }

    [Fact]
    public async Task Smoke_Returns429_OnSecondCallWithinOneMinute()
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SendAiSmokeCommand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<AiSmokeResultDto>>(Array.Empty<AiSmokeResultDto>()));
        var client = await StartAsync(isAdmin: true, sender: sender);

        var first = await client.PostAsync("/api/v1/marineintelligence/admin/ai/smoke", null);
        var second = await client.PostAsync("/api/v1/marineintelligence/admin/ai/smoke", null);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be((HttpStatusCode)429);
    }

    [Fact]
    public async Task Smoke_Returns503_WhenProviderNotConfigured()
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SendAiSmokeCommand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<AiSmokeResultDto>>(
                new AiProviderNotConfiguredException("No AI provider is configured.")));
        var client = await StartAsync(isAdmin: true, sender: sender);

        var response = await client.PostAsync("/api/v1/marineintelligence/admin/ai/smoke", null);

        response.StatusCode.Should().Be((HttpStatusCode)503);
    }

    private async Task<HttpClient> StartAsync(bool isAdmin, ISender sender)
    {
        var port = GetFreeTcpPort();
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["HTTP_PORTS"] = port.ToString();

        builder.Services.AddSingleton(sender);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<SmokeRateLimiter>();
        builder.Services.AddSingleton(FakeInfoAccessor());

        builder.Services
            .AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(isAdmin ? TestAuthHandler.AdminPrincipal : TestAuthHandler.AnonymousPrincipal);

        builder.Services.AddControllers().AddApplicationPart(typeof(AdminAiController).Assembly);

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapControllers();

        await _app.StartAsync();
        return new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
    }

    private static IAizenInfoAccessor FakeInfoAccessor()
    {
        var accessor = Substitute.For<IAizenInfoAccessor>();
        accessor.UserInfoAccessor.UserInfo.Returns(new AizenUserInfo { UserId = 42 });
        return accessor;
    }

    private static int GetFreeTcpPort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.StopAsync();
    }
}

/// <summary>Authenticates every request as whichever ClaimsPrincipal the test registered in DI.</summary>
file sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Test";

    public static readonly ClaimsPrincipal AdminPrincipal = new(new ClaimsIdentity(
        new[] { new Claim(ClaimTypes.Role, "Admin") }, SchemeName));

    public static readonly ClaimsPrincipal AnonymousPrincipal = new(new ClaimsIdentity(
        Array.Empty<Claim>(), SchemeName));

    private readonly ClaimsPrincipal _principal;

    public TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
        ClaimsPrincipal principal)
        : base(options, logger, encoder)
        => _principal = principal;

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        => Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(_principal, SchemeName)));
}
