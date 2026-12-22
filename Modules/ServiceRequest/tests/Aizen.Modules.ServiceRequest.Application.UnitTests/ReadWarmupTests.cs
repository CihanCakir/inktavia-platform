using Aizen.Modules.ServiceRequest.Application.Common;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class ReadWarmupTests
{
    private readonly IServiceRequestRepository _detail = Substitute.For<IServiceRequestRepository>();
    private readonly IServiceRequestRepository _lookup = Substitute.For<IServiceRequestRepository>();

    private async Task Run(CancellationToken token)
    {
        var scopes = new Queue<IServiceRequestRepository>([_detail, _lookup]);
        await using var provider = new ServiceCollection().AddScoped<IServiceRequestRepository>(_ => scopes.Dequeue())
            .BuildServiceProvider(validateScopes: true);
        await ServiceRequestReadWarmup.RunAsync(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance, token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PrimesIndependentlyWithTheSameDeadline(bool detailFails)
    {
        using var deadline = new CancellationTokenSource();
        if (detailFails)
            _detail.GetByIdWithDetailsAsync(-1L, deadline.Token).Returns(Task.FromException<Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest.ServiceRequestEntity?>(new InvalidOperationException()));
        await Run(deadline.Token);
        Assert.Single(_detail.ReceivedCalls());
        Assert.Single(_lookup.ReceivedCalls());
        await _detail.Received(1).GetByIdWithDetailsAsync(-1L, deadline.Token);
        await _lookup.Received(1).GetByIdAsync(-1L, deadline.Token);
    }

    [Fact]
    public async Task CancellationPreventsWork()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(new CancellationToken(true)));
        Assert.Empty(_detail.ReceivedCalls());
        Assert.Empty(_lookup.ReceivedCalls());
    }
}
