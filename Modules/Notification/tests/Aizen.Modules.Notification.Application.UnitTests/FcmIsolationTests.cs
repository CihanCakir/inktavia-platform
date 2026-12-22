using Aizen.Modules.Notification.Abstraction.Enum;
using Aizen.Modules.Notification.Abstraction.RemoteCall;
using Aizen.Modules.Notification.Application.Services;
using Aizen.Modules.Notification.Application.Services.Firebase;
using Aizen.Modules.Notification.Domain.Entities;
using Aizen.Modules.Notification.Domain.Interface.Repository;
using Aizen.Modules.Notification.Domain.Interface.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using FirebaseAdmin;
using System.Security.Cryptography;

namespace Aizen.Modules.Notification.Application.UnitTests;

public sealed class FcmIsolationTests
{
    [Fact]
    public async Task Broken_firebase_credentials_do_not_prevent_in_app_and_email_delivery()
    {
        var repo = Substitute.For<INotificationRepository>();
        var tokens = Substitute.For<IUserDeviceTokenRepository>();
        var options = Options.Create(new PushFirebaseSettings {
            ProjectId = Guid.NewGuid().ToString("N"), PrivateKey = "invalid", ClientEmail = "test@example.invalid"
        });
        var fcm = new FcmSender(options, tokens, NullLogger<FcmSender>.Instance);
        var push = new PushNotificationDispatcher(tokens, repo, fcm, Substitute.For<IPushSender>(),
            NullLogger<PushNotificationDispatcher>.Instance);
        var inApp = new InAppNotificationDispatcher(Substitute.For<IInAppNotificationPusher>(), repo,
            NullLogger<InAppNotificationDispatcher>.Instance);
        var email = new EmailNotificationDispatcher(Substitute.For<IEmailSender>(), repo,
            Substitute.For<INotificationIdentityRemoteCall>(), Options.Create(new NotificationDeepLinkOptions()),
            NullLogger<EmailNotificationDispatcher>.Instance);
        var dispatcher = new CompositeNotificationDispatcher(inApp, push, email,
            Substitute.For<INotificationDispatcher>(), NullLogger<CompositeNotificationDispatcher>.Instance);
        foreach (var channel in new[] { NotificationChannel.InApp, NotificationChannel.Email })
        {
            var item = NotificationEntity.Create(10, NotificationType.ServiceRequestPublished, channel,
                "test", "title", "body", """{"recipientEmail":"owner@example.invalid"}""");
            await dispatcher.DispatchAsync(item, CancellationToken.None);
            Assert.Equal(NotificationStatus.Sent, item.Status);
        }
    }

    [Fact]
    public async Task Concurrent_first_push_uses_one_named_client_without_sending()
    {
        using var key = RSA.Create(2048);
        var id = Guid.NewGuid().ToString("N");
        var settings = new PushFirebaseSettings {
            ProjectId = id, PrivateKey = key.ExportPkcs8PrivateKeyPem(), ClientEmail = "test@example.invalid"
        };
        var senders = Enumerable.Range(0, 8).Select(_ => new FcmSender(Options.Create(settings),
            Substitute.For<IUserDeviceTokenRepository>(), NullLogger<FcmSender>.Instance)).ToArray();
        using var start = new Barrier(senders.Length);
        try
        {
            Assert.Null(FirebaseApp.GetInstance(id));
            var clients = await Task.WhenAll(senders.Select(sender => Task.Factory.StartNew(() =>
            {
                if (!start.SignalAndWait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                return sender.GetMessaging();
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));
            Assert.All(clients, client => Assert.Same(clients[0], client));
        }
        finally
        {
            FirebaseApp.GetInstance(id)?.Delete();
        }
    }

    [Fact]
    public void A_failed_first_push_does_not_poison_future_attempts()
    {
        var settings = new PushFirebaseSettings {
            ProjectId = Guid.NewGuid().ToString("N"), PrivateKey = "invalid", ClientEmail = "test@example.invalid"
        };
        var sender = new FcmSender(Options.Create(settings), Substitute.For<IUserDeviceTokenRepository>(),
            NullLogger<FcmSender>.Instance);
        try
        {
            var error = Assert.Throws<InvalidOperationException>(() => sender.GetMessaging());
            Assert.DoesNotContain("test@example.invalid", error.Message);
            using var key = RSA.Create(2048);
            settings.PrivateKey = key.ExportPkcs8PrivateKeyPem();
            Assert.NotNull(sender.GetMessaging());
        }
        finally
        {
            FirebaseApp.GetInstance(settings.ProjectId)?.Delete();
        }
    }

    [Fact]
    public async Task Failed_initialization_marks_push_failed_and_does_not_disable_other_devices()
    {
        var devices = new List<UserDeviceTokenEntity> {
            UserDeviceTokenEntity.CreateDeviceToken(10, "unreachable", PushPlatform.Fcm)
        };
        var tokens = Substitute.For<IUserDeviceTokenRepository>();
        tokens.GetActiveByUserAsync(10, CancellationToken.None).Returns(devices);
        var web = Substitute.For<IPushSender>();
        web.SendAsync(Arg.Any<UserDeviceTokenEntity>(), Arg.Any<string>(), Arg.Any<string>(),
            Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns("web-delivered");
        var settings = new PushFirebaseSettings {
            ProjectId = Guid.NewGuid().ToString("N"), PrivateKey = "invalid", ClientEmail = "test@example.invalid"
        };
        var fcm = new FcmSender(Options.Create(settings), tokens, NullLogger<FcmSender>.Instance);
        var push = new PushNotificationDispatcher(tokens, Substitute.For<INotificationRepository>(),
            fcm, web, NullLogger<PushNotificationDispatcher>.Instance);
        static NotificationEntity Item() => NotificationEntity.Create(10, NotificationType.ServiceRequestPublished,
            NotificationChannel.Push, "test", "title", "body");

        var mobileOnly = Item();
        await push.DispatchAsync(mobileOnly, CancellationToken.None);
        Assert.Equal(NotificationStatus.Failed, mobileOnly.Status);

        devices.Add(UserDeviceTokenEntity.CreateWebPush(10, "https://example.invalid/device", "test", "test"));
        var mixed = Item();
        await push.DispatchAsync(mixed, CancellationToken.None);
        Assert.Equal(NotificationStatus.Sent, mixed.Status);
    }
}
