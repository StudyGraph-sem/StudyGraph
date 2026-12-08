using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Infrastructure.Persistence.Repositories.Implementations;

public sealed class NotificationRepository(AppDbContext context) : INotificationRepository
{
    public async Task<bool> GetRemindersEnabledAsync(Guid userId, CancellationToken cancellationToken) =>
        await context.Set<UserNotificationSettings>().Where(settings => settings.UserId == userId)
            .Select(settings => (bool?)settings.DeadlineRemindersEnabled).SingleOrDefaultAsync(cancellationToken) ?? true;

    public async Task SetRemindersEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO user_notification_settings ("UserId", "DeadlineRemindersEnabled") VALUES ({userId}, {enabled})
            ON CONFLICT ("UserId") DO UPDATE SET "DeadlineRemindersEnabled" = EXCLUDED."DeadlineRemindersEnabled"
            """, cancellationToken);

    public Task<int> CreateRemindersAsync(DateTime now, DateTime remindUntil, int batchSize, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO deadline_notifications ("Id", "UserId", "TaskId", "DueAt", "CreatedAt", "ReadAt")
            SELECT gen_random_uuid(), task."UserId", task."Id", task."DueAt", {now}, NULL
            FROM study_tasks AS task
            LEFT JOIN user_notification_settings AS settings ON settings."UserId" = task."UserId"
            WHERE task."Status" <> 'Completed' AND task."DueAt" > {now} AND task."DueAt" <= {remindUntil}
                AND COALESCE(settings."DeadlineRemindersEnabled", TRUE)
                AND NOT EXISTS (SELECT 1 FROM deadline_notifications AS notification
                    WHERE notification."UserId" = task."UserId" AND notification."TaskId" = task."Id" AND notification."DueAt" = task."DueAt")
            ORDER BY task."DueAt", task."Id" LIMIT {batchSize}
            ON CONFLICT ("UserId", "TaskId", "DueAt") DO NOTHING
            """, cancellationToken);

    private IQueryable<DeadlineNotification> Active(Guid userId) =>
        context.Set<DeadlineNotification>().AsNoTracking().Where(notification => notification.UserId == userId &&
            context.StudyTasks.Any(task => task.Id == notification.TaskId && task.UserId == userId &&
                task.DueAt == notification.DueAt && task.Status != StudyTaskStatus.Completed));

    public async Task<NotificationPageResponse> ListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = Active(userId);
        var total = await query.CountAsync(cancellationToken);
        var unread = await query.CountAsync(notification => notification.ReadAt == null, cancellationToken);
        var items = await query.Join(context.StudyTasks, notification => notification.TaskId, task => task.Id,
                (notification, task) => new { Notification = notification, TaskTitle = task.Title })
            .OrderByDescending(item => item.Notification.CreatedAt).ThenByDescending(item => item.Notification.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(item => new NotificationResponse(item.Notification.Id, item.Notification.TaskId, item.TaskTitle,
                item.Notification.DueAt, item.Notification.CreatedAt, item.Notification.ReadAt))
            .ToListAsync(cancellationToken);
        return new(items, total, unread, page, pageSize);
    }

    public Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken) =>
        Active(userId).CountAsync(notification => notification.ReadAt == null, cancellationToken);

    public async Task<bool> MarkReadAsync(Guid userId, Guid notificationId, DateTime readAt, CancellationToken cancellationToken) =>
        await Active(userId).Where(notification => notification.Id == notificationId)
            .ExecuteUpdateAsync(update => update.SetProperty(notification => notification.ReadAt, notification => notification.ReadAt ?? readAt), cancellationToken) > 0;
}
