using Aizen.Modules.Notification.Consumers.ServiceRequest;
using MassTransit;
using NSubstitute;

namespace Aizen.Modules.Notification.Application.UnitTests;

public class RequestTimingTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch.AddHours(1);

    [Fact]
    public void SplitsPublishAndTransportTime()
    {
        var context = Substitute.For<ConsumeContext>();
        context.SentTime.Returns(Start.AddMilliseconds(124).UtcDateTime);
        var now = Start.AddMilliseconds(129);
        var sent = RequestTiming.Sent(context, Start.ToOffset(TimeSpan.FromHours(3)), now);
        Assert.Equal(124d, RequestTiming.Ms(Start, sent));
        Assert.Equal(5d, RequestTiming.Ms(sent, now));
        Assert.Equal(0d, RequestTiming.Ms(now, now));
    }

    [Fact]
    public void MissingOrSkewedClockIsUnknown()
    {
        var context = Substitute.For<ConsumeContext>();
        Assert.Null(RequestTiming.Sent(null, Start, Start));
        Assert.Null(RequestTiming.Sent(context, Start, Start));
        foreach (var t in new[] { Start.UtcDateTime.AddMinutes(1), Start.UtcDateTime.AddMinutes(-1), Start.DateTime })
        {
            context.SentTime.Returns(t);
            Assert.Null(RequestTiming.Sent(context, Start, Start));
        }
        Assert.Null(RequestTiming.Ms(Start, Start.AddSeconds(-1)));
        Assert.Null(RequestTiming.Ms(Start, null));
        Assert.Null(RequestTiming.Ms(null, Start));
    }

    [Fact]
    public void SeparatesReceivePipelineWithoutInferringMissingOrNegativeTransport()
    {
        var result = RequestTiming.Split(Start, Start.AddMilliseconds(100), TimeSpan.FromMilliseconds(17));
        Assert.Equal(83d, result.Transit);
        Assert.Equal(17d, result.Pipeline);
        Assert.Null(RequestTiming.Split(null, Start, TimeSpan.FromMilliseconds(1)).Transit);
        Assert.Null(RequestTiming.Split(Start, Start, TimeSpan.FromSeconds(1)).Transit);
        Assert.Null(RequestTiming.Split(Start, Start, TimeSpan.FromSeconds(-1)).Pipeline);
        Assert.Null(RequestTiming.Split(Start, Start, null).Transit);
    }
}
