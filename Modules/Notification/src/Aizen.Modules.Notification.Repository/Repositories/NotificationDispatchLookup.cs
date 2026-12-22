using Aizen.Modules.Notification.Abstraction;
using Aizen.Modules.Notification.Abstraction.Enum;
using Aizen.Modules.Notification.Domain.Interface.Repository;
using Aizen.Modules.Notification.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.Notification.Repository.Repositories;

public sealed class NotificationDispatchLookup(NotificationDbContext db) : INotificationDispatchLookup
{
    public Task<DispatchSettings?> FindAsync(NotificationType type, NotificationChannel channel,
        long recipientId, CancellationToken ct)
    {
        var active = db.NotificationTemplates
            .Where(t => t.IsActive && t.Type == type && t.Channel == channel);

        if (channel != NotificationChannel.Email)
            return active.Select(t => new DispatchSettings(t.TemplateCode, null)).FirstOrDefaultAsync(ct);

        // Read the current opt-out and template code in the same SQL statement.
        // No shared cache of recipient data, and no loading other categories.
        var category = NotificationCategoryMap.Resolve(type);
        return active.Select(t => new DispatchSettings(t.TemplateCode,
            db.NotificationPreferences
                .Where(p => p.UserId == recipientId && p.Category == category && p.Channel == t.Channel)
                .Select(p => (bool?)p.Enabled)
                .FirstOrDefault())).FirstOrDefaultAsync(ct);
    }
}
