using MassTransit;

namespace Aizen.Modules.Notification.Consumers.ServiceRequest;

// Send-to-handler includes transport, queue and scheduling. It is NOT broker-only latency.
// Prepare and directed commit have different envelopes. Never infer a send timestamp.
public static class RequestTiming
{
    public static DateTimeOffset? Sent(ConsumeContext? context, DateTimeOffset published, DateTimeOffset now)
    {
        if (context is null) return null;
        if (context.SentTime is not { Kind: DateTimeKind.Utc } sent) return null;
        var utc = new DateTimeOffset(sent);
        return published != default && published <= utc && utc <= now ? utc : null;
    }

    public static double? Ms(DateTimeOffset? from, DateTimeOffset? to) =>
        from.HasValue && from.Value != default && to.HasValue && to.Value >= from.Value
            ? (to.Value - from.Value).TotalMilliseconds : null;
}
