using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Infrastructure.Persistence.Configurations.Graph;

public sealed class TopicDependencyConfiguration : IEntityTypeConfiguration<TopicDependency>
{
    public void Configure(EntityTypeBuilder<TopicDependency> builder)
    {
        builder.ToTable("topic_dependencies", table => table.HasCheckConstraint("ck_topic_dependencies_distinct", "topic_id <> prerequisite_topic_id"));
        builder.HasKey(link => new { link.TopicId, link.PrerequisiteTopicId });
        builder.Property(link => link.TopicId).HasColumnName("topic_id");
        builder.Property(link => link.PrerequisiteTopicId).HasColumnName("prerequisite_topic_id");
        builder.Property(link => link.RoadmapId).HasColumnName("roadmap_id").IsRequired();
        builder.HasIndex(link => link.TopicId).IsUnique();
        builder.HasOne<Topic>().WithMany().HasForeignKey(link => new { link.RoadmapId, link.TopicId })
            .HasPrincipalKey(topic => new { topic.RoadmapId, topic.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Topic>().WithMany().HasForeignKey(link => new { link.RoadmapId, link.PrerequisiteTopicId })
            .HasPrincipalKey(topic => new { topic.RoadmapId, topic.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}
