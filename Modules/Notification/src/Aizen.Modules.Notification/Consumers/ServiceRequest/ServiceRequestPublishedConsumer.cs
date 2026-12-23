using System.Diagnostics;
using MassTransit;
using Aizen.Core.Messagebus.Abstraction.Consumers;
using Aizen.Core.Messagebus.Abstraction.Messages;
using Aizen.Modules.Notification.Abstraction.Enum;
using Aizen.Modules.Notification.Abstraction.RemoteCall;
using Aizen.Modules.Notification.Application.Command.SendNotification;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aizen.Modules.Notification.Consumers.ServiceRequest;

/// <summary>
/// BE_NF1 (D1) — the region fan-out now fires on <see cref="ServiceRequestPublishedMessage"/>, the event that actually
/// publishes. It previously lived in ServiceRequestCreatedConsumer, bound to ServiceRequestCreatedMessage — a message
/// nothing ever published — so the fan-out never ran (0 provider notifications, 0 web push). The dead consumer has been
/// retired; this consumer replaces it.
/// </summary>
public sealed class ServiceRequestPublishedConsumer
    : AizenBaseMessageConsumer<ServiceRequestPublishedMessage>
{
    private readonly ConsumeContext? _envelope;
    private readonly ISender _sender;
    private readonly INotificationIdentityRemoteCall _identity;
    private readonly ILogger<ServiceRequestPublishedConsumer> _logger;

    public ServiceRequestPublishedConsumer(IServiceProvider sp) : base(sp)
    {
        _envelope = sp.GetService<ConsumeContext>();
        _sender   = sp.GetRequiredService<ISender>();
        _identity = sp.GetRequiredService<INotificationIdentityRemoteCall>();
        _logger   = sp.GetRequiredService<ILogger<ServiceRequestPublishedConsumer>>();
    }

    public override Task<bool> ExecutePrepareMessage(ServiceRequestPublishedMessage message, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var sent = RequestTiming.Sent(_envelope, message.PublishedAt, now);
        var split = RequestTiming.Split(sent, now, _envelope?.ReceiveContext?.ElapsedTime);
        _logger.LogInformation(
            "SR prepare {ServiceRequestId} publishedToSendMs={PublishedToSendMs} sendToPrepareMs={SendToPrepareMs} publishedToPrepareMs={PublishedToPrepareMs} " +
            "prepareTransitMs={PrepareTransitMs} receiveToPrepareMs={ReceiveToPrepareMs}",
            message.ServiceRequestId, RequestTiming.Ms(message.PublishedAt, sent),
            RequestTiming.Ms(sent, now), RequestTiming.Ms(message.PublishedAt, now), split.Transit, split.Pipeline);
        return Task.FromResult(true);
    }

    // Process-local overlap at commit entry, independent of prefetch and queued messages.
    private static int _activeCommits;

    public override async Task ExecuteCommitMessage(ServiceRequestPublishedMessage message, CancellationToken ct)
    {
        var activeAtEntry = Interlocked.Increment(ref _activeCommits);
        try
        {
            await DispatchAsync(message, ct, activeAtEntry);
        }
        finally
        {
            Interlocked.Decrement(ref _activeCommits);
        }
    }

    private async Task DispatchAsync(ServiceRequestPublishedMessage message, CancellationToken ct, int activeAtEntry)
    {
        var now = DateTimeOffset.UtcNow;
        var sent = RequestTiming.Sent(_envelope, message.PublishedAt, now);
        var split = RequestTiming.Split(sent, now, _envelope?.ReceiveContext?.ElapsedTime);
        var started = Stopwatch.GetTimestamp();
        // 1) The owner's "your request is now live / open for offers" confirmation. Supersedes the never-fired
        //    ServiceRequestCreated confirmation (whose event was never published). BE_NF1b: file under the owner's
        //    participant PROFILE id (where the owner inbox + device tokens resolve), not the raw user id.
        var ownerRecipientId = await OwnerRecipientResolver.ResolveAsync(_identity, _logger, message.OwnerUserId, ct);
        var resolved = Stopwatch.GetTimestamp();
        await NotificationChannelDispatch.SendInAppAndEmailAsync(   // BE_NF2: InApp (+web/FCM push) + Email
            _sender, ownerRecipientId, NotificationType.ServiceRequestPublished,
            new Dictionary<string, string>
            {
                { "requestCode", message.RequestCode },
                { "serviceName", message.ServiceCategoryCode },
            },
            $"{{\"serviceRequestId\":{message.ServiceRequestId}}}",
            "ServiceRequest", message.ServiceRequestId, ct);

        var ownerDone = Stopwatch.GetTimestamp();

        // 2) N-C region fan-out — notify providers operating in this city + category. Best-effort: a resolver failure
        //    (Identity down, etc.) must not roll back the owner notification, so it's isolated in its own try/catch.
        await FanOutToAreaProvidersAsync(message, ct);
        _logger.LogInformation(
            "SR commit {ServiceRequestId} sendToCommitMs={SendToCommitMs} publishedToCommitMs={PublishedToCommitMs} " +
            "ownerLookupMs={OwnerLookupMs} ownerDispatchMs={OwnerDispatchMs} fanOutMs={FanOutMs} " +
            "commitTransitMs={CommitTransitMs} receiveToCommitMs={ReceiveToCommitMs} activeCommitsAtEntry={ActiveCommitsAtEntry} commitWorkMs={CommitWorkMs}",
            message.ServiceRequestId, RequestTiming.Ms(sent, now), RequestTiming.Ms(message.PublishedAt, now),
            Stopwatch.GetElapsedTime(started, resolved).TotalMilliseconds,
            Stopwatch.GetElapsedTime(resolved, ownerDone).TotalMilliseconds,
            Stopwatch.GetElapsedTime(ownerDone).TotalMilliseconds, split.Transit, split.Pipeline, activeAtEntry,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    private async Task FanOutToAreaProvidersAsync(ServiceRequestPublishedMessage message, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(message.LocationCityCode))
        {
            _logger.LogDebug("SR {RequestCode} has no LocationCityCode; region fan-out skipped.", message.RequestCode);
            return;
        }

        List<ProviderForAreaResult> providers;
        try
        {
            var response = await _identity.GetProvidersForArea(message.LocationCityCode!, message.ServiceCategoryCode);
            providers = response.Body ?? new List<ProviderForAreaResult>();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Region provider resolution failed for SR {RequestCode} (city={City}, category={Category}); " +
                "owner notified, area fan-out skipped.",
                message.RequestCode, message.LocationCityCode, message.ServiceCategoryCode);
            return;
        }

        // One notification per provider, SEQUENTIALLY (respects the WS2 / single-scoped-DbContext pattern). Exclude the
        // owner so the requester isn't double-notified. RecipientUserId = ProviderProfileId (where provider tokens/
        // prefs/inbox live). Each inherits N-B ServiceRequests gating (in-app always; push only if opted-in+subscribed).
        var sent = 0;
        foreach (var provider in providers.DistinctBy(p => p.ProfileId))
        {
            if (provider.ProfileId == message.OwnerUserId) continue;

            await NotificationChannelDispatch.SendInAppAndEmailAsync(   // BE_NF2: InApp (+web/FCM push) + Email
                _sender, provider.ProfileId, NotificationType.ServiceRequestAreaOpportunity,
                new Dictionary<string, string>
                {
                    { "title",       message.Title },
                    { "requestCode", message.RequestCode },
                },
                $"{{\"serviceRequestId\":{message.ServiceRequestId}}}",
                "ServiceRequest", message.ServiceRequestId, ct);
            sent++;
        }

        _logger.LogInformation(
            "SR {RequestCode} region fan-out: notified {Count} providers in city {City} (category {Category}).",
            message.RequestCode, sent, message.LocationCityCode, message.ServiceCategoryCode);
    }

    public override Task ExecuteRollbackMessage(ServiceRequestPublishedMessage message, AizenMessageError ex, CancellationToken ct)
    {
        _logger.LogWarning("Rollback: ServiceRequestPublishedConsumer for {RequestCode}: {Error}", message.RequestCode, ex.Message);
        return Task.CompletedTask;
    }
}
