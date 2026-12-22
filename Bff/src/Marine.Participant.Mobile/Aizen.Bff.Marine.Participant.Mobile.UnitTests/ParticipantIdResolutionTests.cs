using System.Net;
using System.Reflection;
using System.Security.Claims;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Options;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Core.Infrastructure.Api;
using Aizen.Modules.Identity.Abstraction.Dto.Organizer;
using Aizen.Modules.Identity.Abstraction.Dto.Participant;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests;

public sealed class ParticipantIdResolutionTests
{
    public class IdentityStub : DispatchProxy
    {
        public int Calls;
        public Refit.ApiException? LookupError;
        public ParticipantProfileIdDto? Result;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            Calls++;
            Assert.Equal("verified-sub", Assert.Single(args!));
            if (method!.Name == nameof(IIdentityRemoteCall.GetParticipantProfileByKeycloakSubject))
                return Task.FromResult(new AizenApiResponse<OrganizerProfileDetailDto>
                {
                    Body = new OrganizerProfileDetailDto { Id = 94, UserId = 73 }
                });
            Assert.Equal(nameof(IIdentityRemoteCall.FindParticipantIds), method.Name);
            if (LookupError is not null) throw LookupError;
            return Task.FromResult(new AizenApiResponse<ParticipantProfileIdDto> { Body = Result! });
        }
    }

    private static (ParticipantProfileResolver Resolver, IdentityStub Stub, ParticipantIdentityHolder Holder) Create(bool authenticated)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "verified-sub"), new Claim("participant_profile_id", "999")],
            authenticated ? "test" : null));
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = principal } };
        var context = new ParticipantContext(accessor, Options.Create(new MarineMobileKeycloakOptions()));
        var client = DispatchProxy.Create<IIdentityRemoteCall, IdentityStub>();
        var holder = new ParticipantIdentityHolder();
        return (new ParticipantProfileResolver(context, client, holder, NullLogger<ParticipantProfileResolver>.Instance),
            (IdentityStub)client, holder);
    }

    [Fact]
    public async Task Only_the_authoritative_pair_populates_the_request_holder()
    {
        var (resolver, stub, holder) = Create(true);
        stub.Result = new ParticipantProfileIdDto { UserId = 73, ProfileId = 94 };
        Assert.Equal(94, await resolver.ResolveIdAsync());
        Assert.Equal(73, holder.UserId);
        Assert.Equal(94, holder.ProfileId);
        Assert.Equal(1, stub.Calls);
    }

    [Fact]
    public async Task Unauthenticated_claims_are_never_sent_to_identity()
    {
        var (resolver, stub, holder) = Create(false);
        Assert.Null(await resolver.ResolveIdAsync());
        Assert.False(holder.Resolved);
        Assert.Equal(0, stub.Calls);
    }

    [Fact]
    public async Task Incomplete_identity_pair_does_not_authorize_a_write()
    {
        var (resolver, stub, holder) = Create(true);
        stub.Result = new ParticipantProfileIdDto { ProfileId = 94 };
        Assert.Null(await resolver.ResolveIdAsync());
        Assert.False(holder.Resolved);
    }

    private static Task<Refit.ApiException> Failure(HttpStatusCode status)
        => Refit.ApiException.Create(new HttpRequestMessage(HttpMethod.Get, "http://identity.test/ids"),
            HttpMethod.Get, new HttpResponseMessage(status), new Refit.RefitSettings());

    [Fact]
    public async Task Rolling_upgrade_uses_the_existing_authorized_lookup_for_an_absent_route()
    {
        var (resolver, stub, holder) = Create(true);
        stub.LookupError = await Failure(HttpStatusCode.NotFound);
        Assert.Equal(94, await resolver.ResolveIdAsync());
        Assert.Equal(73, holder.UserId);
        Assert.Equal(94, holder.ProfileId);
        Assert.Equal(2, stub.Calls);
    }

    [Fact]
    public async Task Denied_lookup_never_retries_on_the_legacy_route()
    {
        foreach (var status in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.ServiceUnavailable })
        {
            var (resolver, stub, holder) = Create(true);
            stub.LookupError = await Failure(status);
            Assert.Null(await resolver.ResolveIdAsync());
            Assert.False(holder.Resolved);
            Assert.Equal(1, stub.Calls);
        }
    }
}
