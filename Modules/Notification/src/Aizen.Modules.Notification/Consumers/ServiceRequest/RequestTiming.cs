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

    // ReceiveContext starts in the transport adapter. The residual includes network,
    // broker wait, prefetch and any time before creation of that receive context.
    public static (double? Transit, double? Pipeline) Split(
        DateTimeOffset? sent, DateTimeOffset now, TimeSpan? elapsed)
    {
        if (elapsed is not { } duration || duration < TimeSpan.Zero) return (null, null);
        var total = Ms(sent, now);
        var pipeline = duration.TotalMilliseconds;
        return (total >= pipeline ? total - pipeline : null, pipeline);
    }
}
