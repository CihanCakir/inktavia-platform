using Aizen.Modules.Notification.Application.Command.SendNotification;

namespace Aizen.Modules.Notification.Application.UnitTests;

public class DeliveryCpuTests
{
    [Fact]
    public void OnlyExplicitDevelopmentProfilingIsPermitted()
    {
        Assert.Null(DeliveryCpu.Begin(false));
        Assert.False(DeliveryCpu.EnabledHere(null, () => throw new InvalidOperationException()));
        Assert.False(DeliveryCpu.EnabledHere("1", () => throw new IOException()));
        Assert.False(DeliveryCpu.EnabledHere("1", () => "inktavia-prod"));
        Assert.True(DeliveryCpu.EnabledHere("1", () => "inktavia-dev"));
    }

    [Fact]
    public async Task SeparateFlowsResumeAndStopChargingAtDisposal()
    {
        if (!OperatingSystem.IsLinux() || !Environment.Is64BitProcess) return;
        async Task Exercise(DeliveryCpu.Part part)
        {
            using var meter = DeliveryCpu.Begin(true);
            Assert.NotNull(meter);
            await Task.Yield();
            meter.Next(part);
            Thread.SpinWait(10000);
            await Task.Delay(5);
            Thread.SpinWait(10000);
            meter.Dispose();
            Assert.True(meter.Valid);
            Assert.True(meter.Ms(part) > 0);
            Assert.Equal(0, meter.Ms(DeliveryCpu.Part.Refresh));
            var old = meter.Ms(part);
            await Task.Yield();
            Assert.Equal(old, meter.Ms(part));
        }
        await Task.WhenAll(Exercise(DeliveryCpu.Part.Render), Exercise(DeliveryCpu.Part.Dispatch));
    }
}
