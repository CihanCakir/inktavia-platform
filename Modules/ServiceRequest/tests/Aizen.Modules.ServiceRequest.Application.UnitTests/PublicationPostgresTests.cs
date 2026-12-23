using Aizen.Core.Infrastructure.Api;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Core.CQRS.Abstraction.Handler;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Realtime.Abstraction.Interfaces;
using Aizen.Core.UnitOfWork.Abstraction;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Publication;
using Aizen.Modules.ServiceRequest.Application.Realtime;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Aizen.Modules.ServiceRequest.Repository.Repositories;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

// Opt in with an empty throw-away database on a dedicated socket in an isolated test pod.
public sealed class PublicationPostgresTests
{
    public sealed class SocketFactAttribute : FactAttribute
    {
        public SocketFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SR_OUTBOX_POSTGRES")))
                Skip = "Requires an isolated PostgreSQL socket fixture";
        }
    }

    [SocketFact]
    public async Task RealDecoratorCommitsBeforeSignalRollbackDoesNotLeakAndWorkersCompete()
    {
        var suffix = Environment.GetEnvironmentVariable("SR_OUTBOX_POSTGRES");
        Assert.Matches("^[a-z]{1,16}$", suffix!);
        var cs = $"Host=/var/run/postgresql;Database=sr_fixture_{suffix};Username=postgres;Pooling=false";
        var opts = new DbContextOptionsBuilder<ServiceRequestDbContext>().UseNpgsql(cs).Options;
        await using var db = new ServiceRequestDbContext(opts);
        Assert.False((await db.Database.GetAppliedMigrationsAsync()).Any());
        await db.Database.MigrateAsync();
        var entity = ServiceRequestEntity.Create("SRT", 7, 5, "MECH", null, "Work", null,
            ServiceRequestPriority.Normal, null, null, null, null, null, null, null, null, null);
        db.ServiceRequests.Add(entity);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        // Exercise both compiled paths against the actual provider. Roll back the fixture edits
        // before the existing CQRS rollback/commit assertions run on the same row.
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var repository = new ServiceRequestRepository(db);
            var cities = Substitute.For<IServiceRequestReferenceDataRemoteCall>();
            var preflight = new PublishCityPreflight(db, cities);
            foreach (var city in new[] { "34", "35" })
            {
                var tracked = await repository.GetByIdAsync(entity.Id);
                Assert.NotNull(tracked);
                Assert.Same(tracked, Assert.Single(db.ServiceRequests.Local));
                db.Entry(tracked).Property(x => x.LocationCityCode).CurrentValue = city;
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
                cities.GetCity("TR", city).Returns(new AizenApiResponse<SrCityValidationDto>(
                    AizenResponseHeader.Success(), new SrCityValidationDto { CountryCode = "TR", CityCode = city, IsActive = true }));
                await preflight.Handle(new PublishServiceRequestCommand(entity.Id),
                    _ => Task.FromResult<UpdateServiceRequestResponse>(null!), default);
                await cities.Received(1).GetCity("TR", city);
                Assert.Empty(db.ChangeTracker.Entries());
            }
            var row = await repository.GetByIdAsync(entity.Id);
            Assert.NotNull(row);
            db.Entry(row).Property(x => x.IsDeleted).CurrentValue = true;
            await db.SaveChangesAsync();
            Assert.Null(await repository.GetByIdAsync(entity.Id));
            await tx.RollbackAsync();
        }
        db.ChangeTracker.Clear();
        var live = Substitute.For<IRealtimePublisher>();
        bool premature = false;
        live.WhenForAnyArgs(x => x.PublishToUserAsync(default!, default!, default!, default))
            .Do(_ => premature |= db.Database.CurrentTransaction != null);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMediatR(x => x.RegisterServicesFromAssembly(typeof(AizenCommandHandler<,>).Assembly));
        services.AddRequestPublication();
        services.AddSingleton(db);
        services.AddSingleton(live);
        services.AddScoped<ServiceRequestRealtimePublisher>();
        services.AddScoped<IServiceRequestRepository, ServiceRequestRepository>();
        var info = Substitute.For<IAizenInfoAccessor>();
        info.UserInfoAccessor.UserInfo.Returns(new AizenUserInfo { UserId = 7 });
        services.AddSingleton(info);
        services.AddSingleton(Substitute.For<IServiceRequestReferenceDataRemoteCall>());
        var fail = true;
        var uow = Substitute.For<IAizenUnitOfWork>();
        uow.DbContext.Returns(db);
        uow.SaveChangesAsync().Returns(async _ =>
        {
            var n = await db.SaveChangesAsync();
            if (fail) throw new IOException("Failure between save and commit");
            return n;
        });
        services.AddSingleton(uow);
        services.AddScoped<IRequestHandler<PublishServiceRequestCommand,UpdateServiceRequestResponse>, PublishServiceRequestCommandHandler>();
        services.AddSingleton(Substitute.For<IAizenMessagePublisher>());
        services.AddScoped<IRequestHandler<CancelServiceRequestCommand,CancelServiceRequestResponse>, CancelServiceRequestCommandHandler>();
        var decorator = typeof(AizenCommandHandler<,>).Assembly.GetType("Aizen.Core.CQRS.Decorator.AizenCommandHandlerDecorator`2", true)!;
        services.Decorate(typeof(IRequestHandler<,>), decorator);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        await Assert.ThrowsAsync<IOException>(() => sender.Send(new PublishServiceRequestCommand(entity.Id)));
        db.ChangeTracker.Clear();
        Assert.Empty(live.ReceivedCalls());
        Assert.False(await db.Set<PublishedRequestOutbox>().AnyAsync());
        Assert.Equal(ServiceRequestStatus.Draft, (await db.ServiceRequests.AsNoTracking().SingleAsync()).Status);
        fail = false;
        await sender.Send(new PublishServiceRequestCommand(entity.Id));
        Assert.Equal(2, live.ReceivedCalls().Count());
        Assert.False(premature);
        Assert.Equal(ServiceRequestStatus.Open, (await db.ServiceRequests.AsNoTracking().SingleAsync()).Status);
        // The cancellation SignalR refresh must run after commit, never on rollback.
        live.ClearReceivedCalls();
        db.ChangeTracker.Clear();
        fail = true;
        CancelServiceRequestCommand Cancel() => new(entity.Id, new() { Reason = "test" }) { RequireOwner = true };
        await Assert.ThrowsAsync<IOException>(() => sender.Send(Cancel()));
        Assert.Empty(live.ReceivedCalls());
        db.ChangeTracker.Clear();
        Assert.Equal(ServiceRequestStatus.Open, (await db.ServiceRequests.AsNoTracking().SingleAsync()).Status);
        fail = false;
        await sender.Send(Cancel());
        Assert.False(premature);
        Assert.Equal(2, live.ReceivedCalls().Count());
        Assert.Equal(ServiceRequestStatus.Cancelled, (await db.ServiceRequests.AsNoTracking().SingleAsync()).Status);
        Assert.Single(await db.Set<PublishedRequestOutbox>().ToListAsync());

        var transport = Substitute.For<IPublicationTransport>();
        async Task<int> Drain()
        {
            await using var worker = new ServiceRequestDbContext(opts);
            return await new PublicationBatch(worker, transport, NullLogger<PublicationBatch>.Instance).DrainAsync(default);
        }
        var counts = await Task.WhenAll(Drain(), Drain());
        Assert.Equal(1, counts.Sum());
        Assert.Single(transport.ReceivedCalls());
        Assert.False(await db.Set<PublishedRequestOutbox>().AnyAsync());
    }
}
