using Aizen.Core.Infrastructure.Api;
using Aizen.Core.Messagebus.Abstraction.Messages;
using Aizen.Modules.Notification.Abstraction.Enum;
using Aizen.Modules.Notification.Abstraction.RemoteCall;
using Aizen.Modules.Notification.Application.Command.SendNotification;
using Aizen.Modules.Notification.Consumers.ServiceRequest;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using FluentAssertions;
using MassTransit;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aizen.Modules.Notification.Application.UnitTests;


public sealed class ProviderFanOutTests
{
    [Fact]
    public async Task RepeatedAreaMatchesOnlyIssueOnePairPerProviderInThisEvent()
    {
        var services = new ServiceCollection();
        var sender = Substitute.For<ISender>();
        var identity = Substitute.For<INotificationIdentityRemoteCall>();
        identity.GetParticipantProfileIdByUserId(22).Returns(new AizenApiResponse<ParticipantProfileIdResult>(
            AizenResponseHeader.Success(), new ParticipantProfileIdResult { ProfileId = 29 }));
        identity.GetProvidersForArea("34", "MECH").Returns(new AizenApiResponse<List<ProviderForAreaResult>>(
            AizenResponseHeader.Success(), [new() { ProfileId = 31 }, new() { ProfileId = 31 }, new() { ProfileId = 32 }]));
        services.AddSingleton(sender);
        services.AddSingleton(identity);
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(Substitute.For<IRequestClient<AizenPrepareMessage<ServiceRequestPublishedMessage>>>());
        services.AddSingleton(Substitute.For<IRequestClient<AizenCommitMessage<ServiceRequestPublishedMessage>>>());
        services.AddSingleton(Substitute.For<IRequestClient<AizenRollbackMessage<ServiceRequestPublishedMessage>>>());
        await using var provider = services.BuildServiceProvider();
        await new ServiceRequestPublishedConsumer(provider).ExecuteCommitMessage(new()
        {
            OwnerUserId = 22, ServiceRequestId = 7, LocationCityCode = "34", ServiceCategoryCode = "MECH",
            RequestCode = "TEST", Title = "Test"
        }, default);
        var commands = sender.ReceivedCalls().SelectMany(x => x.GetArguments()).OfType<SendNotificationCommand>().ToList();
        Assert.Equal(6, commands.Count);
        foreach (var id in new long[] { 29, 31, 32 })
            Assert.Equal(new[] { NotificationChannel.InApp, NotificationChannel.Email },
                commands.Where(c => c.RecipientUserId == id).Select(c => c.Channel));
    }
}
