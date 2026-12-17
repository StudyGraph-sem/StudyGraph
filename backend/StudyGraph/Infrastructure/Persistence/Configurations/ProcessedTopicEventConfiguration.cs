using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StudyGraph.Domain.Entities;
namespace StudyGraph.Infrastructure.Persistence.Configurations;

public sealed class ProcessedTopicEventConfiguration : IEntityTypeConfiguration<ProcessedTopicEvent>
{
    public void Configure(EntityTypeBuilder<ProcessedTopicEvent> builder)
    {
        builder.ToTable("processed_topic_events");
        builder.HasKey(x => x.EventId);
        builder.Property(x => x.PayloadHash).HasMaxLength(64).IsRequired();
    }
}
