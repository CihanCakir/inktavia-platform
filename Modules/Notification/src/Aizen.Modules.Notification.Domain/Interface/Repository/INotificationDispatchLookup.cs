using Aizen.Modules.Notification.Abstraction.Enum;

namespace Aizen.Modules.Notification.Domain.Interface.Repository;

public sealed record DispatchSettings(string TemplateCode, bool? EmailEnabled);

public interface INotificationDispatchLookup
{
    // A missing preference is distinct from an explicit opt-out.
    Task<DispatchSettings?> FindAsync(NotificationType type, NotificationChannel channel,
        long recipientId, CancellationToken ct);
}
