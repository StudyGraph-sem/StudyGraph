using StudyGraph.Application.DTOs.Responses;

namespace StudyGraph.Application.Repositories.Interfaces;

public interface INotificationRepository
{
    Task<bool> GetRemindersEnabledAsync(Guid userId, CancellationToken cancellationToken);
    Task SetRemindersEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken);
    Task<int> CreateRemindersAsync(DateTime now, DateTime remindUntil, int batchSize, CancellationToken cancellationToken);
    Task<NotificationPageResponse> ListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken);
    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> MarkReadAsync(Guid userId, Guid notificationId, DateTime readAt, CancellationToken cancellationToken);
}
