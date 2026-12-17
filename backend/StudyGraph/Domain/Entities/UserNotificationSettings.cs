namespace StudyGraph.Domain.Entities;

public sealed class UserNotificationSettings
{
    public Guid UserId { get; set; }
    public bool DeadlineRemindersEnabled { get; set; } = true;
}
