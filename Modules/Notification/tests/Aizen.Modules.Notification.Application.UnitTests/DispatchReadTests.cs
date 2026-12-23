using Aizen.Modules.Notification.Domain.Interface.Repository;
using Aizen.Modules.Notification.Repository.Repositories;
using Aizen.Core.Cache.Abstraction;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Modules.Notification.Abstraction.Enum;
using Aizen.Modules.Notification.Application.Command.SendNotification;
using Aizen.Modules.Notification.Application.Services;
using Aizen.Modules.Notification.Domain.Entities;
using Aizen.Modules.Notification.Domain.Interface.Service;
using Aizen.Modules.Notification.Repository;
using Aizen.Modules.Notification.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aizen.Modules.Notification.Application.UnitTests;

public sealed class DispatchReadTests
{
    private sealed class Reads : IMaterializationInterceptor
    {
        public int Loaded { get; private set; }

        public object InitializedInstance(MaterializationInterceptionData data, object entity)
        {
            if (entity is NotificationPreferenceEntity or NotificationTemplateEntity) Loaded++;
            return entity;
        }
    }

    [Fact]
    public async Task Muted_email_never_reaches_delivery_or_loads_full_template_and_preference_entities()
    {
        var reads = new Reads();
        await using var db = new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).AddInterceptors(reads).Options);
        const NotificationType type = NotificationType.ServiceRequestPublished;
        db.Add(NotificationTemplateEntity.Create("live", "Live", type, NotificationChannel.Email, "title", "body"));
        db.Add(NotificationPreferenceEntity.Create(22, NotificationCategory.ServiceRequests, NotificationChannel.Email, true));
        db.Add(NotificationPreferenceEntity.Create(21, NotificationCategory.Messages, NotificationChannel.Email, true));
        db.Add(NotificationPreferenceEntity.Create(21, NotificationCategory.ServiceRequests, NotificationChannel.Email, false));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await using var provider = new ServiceCollection().AddSingleton(db).AddNotificationRepository().BuildServiceProvider();
        using var scope = provider.CreateScope();
        var handler = ActivatorUtilities.CreateInstance<SendNotificationCommandHandler>(scope.ServiceProvider,
            Substitute.For<INotificationDispatcher>(), Substitute.For<ITemplateRenderer>(),
            Substitute.For<ILocaleResolver>(), Substitute.For<IAizenDistributedCache>(),
            Substitute.For<IAizenMessagePublisher>(), NullLogger<SendNotificationCommandHandler>.Instance);
        var response = await handler.Handle(new SendNotificationCommand {
            RecipientUserId = 21, Type = type, Channel = NotificationChannel.Email
        }, CancellationToken.None);
        Assert.NotNull(response);
        Assert.False(response.Dispatched);
        Assert.Empty(await db.Notifications.ToListAsync());
        Assert.Equal(0, reads.Loaded);
    }

    [Fact]
    public async Task Reads_only_the_matching_cell_and_observes_changes_without_cache()
    {
        await using var db = new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        const NotificationType type = NotificationType.ServiceRequestPublished;
        db.Add(NotificationTemplateEntity.Create("mail", "Mail", type, NotificationChannel.Email, "t", "b"));
        db.Add(NotificationTemplateEntity.Create("app", "App", type, NotificationChannel.InApp, "t", "b"));
        var pref = NotificationPreferenceEntity.Create(21, NotificationCategory.ServiceRequests, NotificationChannel.Email, false);
        db.Add(pref);
        db.Add(NotificationPreferenceEntity.Create(22, NotificationCategory.ServiceRequests, NotificationChannel.Email, true));
        await db.SaveChangesAsync();

        var lookup = new NotificationDispatchLookup(db);
        Task<DispatchSettings?> Email(long id) => lookup.FindAsync(type, NotificationChannel.Email, id, default);
        Assert.Equal(new DispatchSettings("MAIL", false), await Email(21));
        Assert.Equal(new DispatchSettings("MAIL", true), await Email(22));
        Assert.Equal(new DispatchSettings("MAIL", null), await Email(23));
        Assert.Equal(new DispatchSettings("APP", null), await lookup.FindAsync(type, NotificationChannel.InApp, 21, default));
        Assert.Null(await lookup.FindAsync(type, NotificationChannel.Sms, 21, default));
        pref.SetEnabled(true);
        await db.SaveChangesAsync();
        Assert.Equal(new DispatchSettings("MAIL", true), await Email(21));
    }

    [Theory]
    [InlineData(NotificationChannel.InApp, 1)]
    [InlineData(NotificationChannel.Email, 0)]
    public async Task Only_inbox_writes_invalidate_the_inbox_generation(NotificationChannel channel, int expected)
    {
        await using var db = new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        const NotificationType type = NotificationType.ServiceRequestAreaOpportunity;
        db.Add(NotificationTemplateEntity.Create("live", "Live", type, channel, "title", "body"));
        await db.SaveChangesAsync();
        await using var provider = new ServiceCollection().AddSingleton(db).AddNotificationRepository().BuildServiceProvider();
        using var scope = provider.CreateScope();
        var cache = Substitute.For<IAizenDistributedCache>();
        var locale = Substitute.For<ILocaleResolver>();
        locale.ResolveAsync(21, default).Returns("tr");
        var renderer = Substitute.For<ITemplateRenderer>();
        renderer.RenderAsync("LIVE", channel, "tr", Arg.Any<IReadOnlyDictionary<string,string>>(), default)
            .Returns(new Aizen.Modules.Notification.Domain.Model.RenderedContent("title", "body", null));
        var handler = ActivatorUtilities.CreateInstance<SendNotificationCommandHandler>(scope.ServiceProvider,
            Substitute.For<INotificationDispatcher>(), renderer, locale, cache,
            Substitute.For<IAizenMessagePublisher>(), NullLogger<SendNotificationCommandHandler>.Instance);
        await handler.Handle(new SendNotificationCommand {
            RecipientUserId = 21, Type = type, Channel = channel, Variables = new()
        }, CancellationToken.None);
        Assert.Equal(channel, (await db.Notifications.SingleAsync()).Channel);
        Assert.Equal(expected, cache.ReceivedCalls().Count(c => c.GetArguments().Contains("notif:gen:21")));
    }
}
