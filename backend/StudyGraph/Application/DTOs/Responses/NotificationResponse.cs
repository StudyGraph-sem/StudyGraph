namespace StudyGraph.Application.DTOs.Responses;

public sealed record NotificationSettingsResponse(bool DeadlineRemindersEnabled, int ReminderHoursBeforeDeadline);
public sealed record NotificationResponse(Guid Id, Guid TaskId, string TaskTitle, DateTime DueAt, DateTime CreatedAt, DateTime? ReadAt);
public sealed record NotificationPageResponse(IReadOnlyList<NotificationResponse> Items, int TotalCount, int UnreadCount, int Page, int PageSize);
public sealed record UnreadNotificationCountResponse(int UnreadCount);
