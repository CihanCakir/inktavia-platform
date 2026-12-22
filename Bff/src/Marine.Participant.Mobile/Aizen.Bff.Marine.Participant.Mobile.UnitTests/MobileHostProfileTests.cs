using Aizen.Bff.Marine.Participant.Mobile.Extensions;
using Aizen.Core.InfoAccessor.Abstraction;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests;

public sealed class MobileHostProfileTests
{
    [Fact]
    public void Normal_replicas_keep_the_realtime_consumer()
    {
        foreach (var value in new string?[] { null, "", "0", "invalid", "false" })
        {
            var profile = MobileHostProfile.Create(value);
            Assert.Equal(AppType.Bff, profile.Type);
            Assert.Contains(AppType.Worker, profile.TypeInclude);
        }
    }

    [Fact]
    public void Http_only_probe_does_not_compete_for_mobile_notifications()
    {
        var profile = MobileHostProfile.Create("1");
        Assert.Equal(AppType.Bff, profile.Type);
        Assert.DoesNotContain(AppType.Worker, profile.TypeInclude);
    }
}
