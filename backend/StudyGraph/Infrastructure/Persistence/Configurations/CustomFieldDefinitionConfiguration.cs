using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StudyGraph.Domain.Entities;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Infrastructure.Persistence.Configurations;

public class CustomFieldDefinitionConfiguration : IEntityTypeConfiguration<CustomFieldDefinition>
{
    public void Configure(EntityTypeBuilder<CustomFieldDefinition> builder)
    {
        builder.ToTable("custom_field_definitions");
        builder.HasKey(cfd => cfd.Id);
        
        builder.Property(cfd => cfd.Title)
            .HasMaxLength(200)
            .IsRequired();
        
        builder.Property(cfd => cfd.Type)
            .IsRequired();
        
        builder.HasIndex(cfd => cfd.TopicId);
        builder.HasOne<Topic>()
            .WithMany()
            .HasForeignKey(cfd => cfd.TopicId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}