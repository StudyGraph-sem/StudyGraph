using System.ComponentModel.DataAnnotations;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;

namespace StudyGraph.Application.Services.Implementations;

public sealed class NotificationService(INotificationRepository repository, TimeProvider clock) : INotificationService
{
    private const int ReminderHours = 24;

    public async Task<NotificationSettingsResponse> GetSettingsAsync(Guid userId, CancellationToken cancellationToken) =>
        new(await repository.GetRemindersEnabledAsync(userId, cancellationToken), ReminderHours);

    public async Task<NotificationSettingsResponse> UpdateSettingsAsync(Guid userId, bool enabled, CancellationToken cancellationToken)
    {
        await repository.SetRemindersEnabledAsync(userId, enabled, cancellationToken);
        return new(enabled, ReminderHours);
    }

    public Task<int> CreateDueRemindersAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return repository.CreateRemindersAsync(now, now.AddHours(ReminderHours), 500, cancellationToken);
    }

    public Task<NotificationPageResponse> ListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (page is < 1 or > 10000 || pageSize is < 1 or > 100)
            throw new ValidationException("Укажите страницу от 1 до 10000 и размер страницы от 1 до 100.");
        return repository.ListAsync(userId, page, pageSize, cancellationToken);
    }

    public Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken) =>
        repository.CountUnreadAsync(userId, cancellationToken);

    public Task<bool> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken) =>
        repository.MarkReadAsync(userId, notificationId, clock.GetUtcNow().UtcDateTime, cancellationToken);
}
