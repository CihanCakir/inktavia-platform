using System.Reflection;
using Aizen.Core.Cache.Abstraction;
using Aizen.Core.Security;
using Aizen.Modules.Vessel.Repository.Service;
using Xunit;

namespace Aizen.Modules.Vessel.Repository.UnitTests;

public sealed class VesselListEvictionTests
{
    public class EvictionProbe : DispatchProxy
    {
        public List<string> Keys { get; } = [];
        public Func<int, Task<bool>> Delete { get; set; } = _ => Task.FromResult(true);

        protected override object Invoke(MethodInfo? method, object?[]? args)
        {
            Assert.Equal(nameof(IAizenDistributedCache.RemoveReadCacheEntry), method!.Name);
            Keys.Add((string)args![0]!);
            return Delete(Keys.Count);
        }
    }

    private static (VesselCacheInvalidationService Service, EvictionProbe Probe) Create()
    {
        var cache = DispatchProxy.Create<IAizenDistributedCache, EvictionProbe>();
        return (new VesselCacheInvalidationService(cache), (EvictionProbe)cache);
    }

    [Fact]
    public async Task InternallyCancelledDelete_RetriesOnlySameListKey_AlreadyAbsentIsSuccess()
    {
        var (service, probe) = Create();
        probe.Delete = n => n == 1 ? Task.FromCanceled<bool>(new CancellationToken(true)) : Task.FromResult(false);
        await service.InvalidateUserVesselListAsync(42);
        var key = AizenQueryCacheKey.For("GetUserVesselsQueryHandler", ("UserId", 42L), ("PageIndex", 0), ("PageSize", 20));
        Assert.Equal(new[] { key, key }, probe.Keys);
    }

    [Fact]
    public async Task CallerAlreadyCancelled_SkipsRedis()
    {
        var (service, probe) = Create();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.InvalidateUserVesselListAsync(42, new CancellationToken(true)));
        Assert.Empty(probe.Keys);
    }

    [Fact]
    public async Task CallerCancelsDuringDelete_DoesNotRetry()
    {
        using var cts = new CancellationTokenSource();
        var (service, probe) = Create();
        probe.Delete = _ => { cts.Cancel(); return Task.FromCanceled<bool>(cts.Token); };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.InvalidateUserVesselListAsync(42, cts.Token));
        Assert.Single(probe.Keys);
    }

    [Fact]
    public async Task TwoInternalCancellations_PropagateAfterOneRetry()
    {
        var (service, probe) = Create();
        probe.Delete = _ => Task.FromCanceled<bool>(new CancellationToken(true));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.InvalidateUserVesselListAsync(42));
        Assert.Equal(2, probe.Keys.Count);
    }

    [Fact]
    public async Task OtherErrors_AreNotRetriedOrHidden()
    {
        var (service, probe) = Create();
        probe.Delete = _ => throw new InvalidOperationException();
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.InvalidateUserVesselListAsync(42));
        Assert.Single(probe.Keys);
    }

    [Fact]
    public async Task NormalDelete_HasNoExtraCalls()
    {
        var (service, probe) = Create();
        await service.InvalidateUserVesselListAsync(42);
        Assert.Single(probe.Keys);
    }
}
