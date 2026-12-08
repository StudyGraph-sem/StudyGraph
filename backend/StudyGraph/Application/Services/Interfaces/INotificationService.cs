using StudyGraph.Application.DTOs.Responses;

namespace StudyGraph.Application.Services.Interfaces;

public interface INotificationService
{
    Task<NotificationSettingsResponse> GetSettingsAsync(Guid userId, CancellationToken cancellationToken);
    Task<NotificationSettingsResponse> UpdateSettingsAsync(Guid userId, bool enabled, CancellationToken cancellationToken);
    Task<int> CreateDueRemindersAsync(CancellationToken cancellationToken);
    Task<NotificationPageResponse> ListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken);
    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken);
}
