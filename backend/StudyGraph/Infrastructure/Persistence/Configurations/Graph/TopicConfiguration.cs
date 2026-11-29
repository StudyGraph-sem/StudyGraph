using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Infrastructure.Persistence.Configurations.Graph;

public sealed class TopicConfiguration : IEntityTypeConfiguration<Topic>
{
    public void Configure(EntityTypeBuilder<Topic> builder)
    {
        builder.ToTable("topics", table =>
        {
            table.HasCheckConstraint("ck_topics_importance_weight", "importance_weight > 0");
            table.HasCheckConstraint("ck_topics_study_status", "study_status IN ('not_started', 'in_progress', 'completed')");
            table.HasCheckConstraint("ck_topics_level", "level IS NULL OR level >= 1");
        });
        builder.HasKey(topic => topic.Id);
        builder.HasAlternateKey(topic => new { topic.RoadmapId, topic.Id });
        builder.Property(topic => topic.Id).HasColumnName("id");
        builder.Property(topic => topic.RoadmapId).HasColumnName("roadmap_id").IsRequired();
        builder.Property(topic => topic.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(topic => topic.Description).HasColumnName("description");
        builder.Property(topic => topic.StudyStatus).HasColumnName("study_status").HasMaxLength(20)
            .HasConversion(new ValueConverter<StudyStatus, string>(
                status => ToDatabaseStatus(status), value => FromDatabaseStatus(value))).IsRequired();
        builder.Property(topic => topic.ImportanceWeight).HasColumnName("importance_weight").HasPrecision(8, 2).IsRequired();
        builder.Property(topic => topic.PositionX).HasColumnName("position_x").HasPrecision(12, 3);
        builder.Property(topic => topic.PositionY).HasColumnName("position_y").HasPrecision(12, 3);
        builder.Property(topic => topic.Level).HasColumnName("level");
        builder.HasOne<Roadmap>().WithMany().HasForeignKey(topic => topic.RoadmapId).OnDelete(DeleteBehavior.Restrict);
    }

    private static string ToDatabaseStatus(StudyStatus status) => status switch
    {
        StudyStatus.NotStarted => "not_started",
        StudyStatus.InProgress => "in_progress",
        StudyStatus.Completed => "completed",
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    private static StudyStatus FromDatabaseStatus(string status) => status switch
    {
        "not_started" => StudyStatus.NotStarted,
        "in_progress" => StudyStatus.InProgress,
        "completed" => StudyStatus.Completed,
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };
}
