using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Infrastructure.Persistence.Configurations;

public sealed class NotificationSettingsConfiguration : IEntityTypeConfiguration<UserNotificationSettings>
{
    public void Configure(EntityTypeBuilder<UserNotificationSettings> builder)
    {
        builder.ToTable("user_notification_settings");
        builder.HasKey(settings => settings.UserId);
        builder.HasOne<User>().WithOne().HasForeignKey<UserNotificationSettings>(settings => settings.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class DeadlineNotificationConfiguration : IEntityTypeConfiguration<DeadlineNotification>
{
    public void Configure(EntityTypeBuilder<DeadlineNotification> builder)
    {
        builder.ToTable("deadline_notifications");
        builder.HasKey(notification => notification.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(notification => notification.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<StudyTask>().WithMany().HasForeignKey(notification => notification.TaskId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(notification => new { notification.UserId, notification.TaskId, notification.DueAt }).IsUnique();
        builder.HasIndex(notification => new { notification.UserId, notification.CreatedAt });
    }
}
