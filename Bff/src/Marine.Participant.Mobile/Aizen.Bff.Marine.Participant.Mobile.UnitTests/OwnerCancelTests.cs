using System.Reflection;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Core.RemoteCall.Abstraction;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.ServiceRequest;
using Aizen.Bff.Marine.Participant.Mobile.UnitTests.CargoDry;
using Aizen.Core.Infrastructure.Exception;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests;

public sealed class OwnerCancelTests
{
    private sealed class Resolver : IParticipantProfileResolver
    {
        public Task<ParticipantProfileResolution> ResolveAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<long?> ResolveIdAsync(CancellationToken cancellationToken = default) => Task.FromResult<long?>(17);
    }

    private static CancelMobileServiceRequestCommandHandler Handler(FakeServiceRequestRemoteCall client, long userId = 7)
    {
        var holder = new ParticipantIdentityHolder();
        holder.Set(userId, 17);
        return new(new Resolver(), holder, client, null!, NullLogger<CancelMobileServiceRequestCommandHandler>.Instance);
    }

    [Fact]
    public void MobileMustUseTheOwnerRoute()
    {
        var method = typeof(IServiceRequestRemoteCall).GetMethod(nameof(IServiceRequestRemoteCall.Cancel))!;
        Assert.Equal("/api/v1/service-requests/my/{serviceRequestId}/cancel",
            method.GetCustomAttribute<AizenRemoteCallPatch>()!.Path);
    }

    [Fact]
    public async Task RejectedCancelDoesNotReadDetailOrFallBackToAdmin()
    {
        var client = new FakeServiceRequestRemoteCall { RejectCancel = true };
        await Assert.ThrowsAsync<AizenBusinessException>(() => Handler(client).Handle(new(42, new()), default));
        Assert.Equal(new[] { "cancel" }, client.Calls);
    }

    [Fact]
    public async Task OnlyReadsDetailAfterSuccessfulOwnerCancel()
    {
        var client = new FakeServiceRequestRemoteCall();
        Assert.NotNull(await Handler(client).Handle(new(42, new()), default));
        Assert.Equal(new[] { "cancel", "detail" }, client.Calls);
    }

    [Fact]
    public async Task MissingIdentityFailsBeforeCallingModule()
    {
        var client = new FakeServiceRequestRemoteCall();
        await Assert.ThrowsAsync<AizenBusinessException>(() => Handler(client, 0).Handle(new(42, new()), default));
        Assert.Empty(client.Calls);
    }

    [Fact]
    public async Task NeverReturnsAnotherOwnersDetail()
    {
        var client = new FakeServiceRequestRemoteCall { OwnerId = 8 };
        await Assert.ThrowsAsync<AizenBusinessException>(() => Handler(client).Handle(new(42, new()), default));
    }
}
