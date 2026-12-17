using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Infrastructure.Persistence.Configurations;

public class CustomFieldValueConfiguration : IEntityTypeConfiguration<CustomFieldValue>
{
    public void Configure(EntityTypeBuilder<CustomFieldValue> builder)
    {
        builder.ToTable("custom_field_values");
        builder.HasKey(cfv => cfv.Id);
        
        builder.Property(cfv => cfv.Value)
            .IsRequired();
        
        builder.HasIndex(cfv => new
            {
                cfv.NoteId,
                cfv.CustomFieldDefinitionId
            })
            .IsUnique();
        
        builder.HasOne<CustomFieldDefinition>()
            .WithMany()
            .HasForeignKey(cfv => cfv.CustomFieldDefinitionId)
            .OnDelete(DeleteBehavior.Cascade);
        
        builder.HasOne<Note>()
            .WithMany()
            .HasForeignKey(cfv => cfv.NoteId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}