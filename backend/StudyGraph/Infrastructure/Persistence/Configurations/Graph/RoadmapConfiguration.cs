using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Infrastructure.Persistence.Configurations.Graph;

public sealed class RoadmapConfiguration : IEntityTypeConfiguration<Roadmap>
{
    public void Configure(EntityTypeBuilder<Roadmap> builder)
    {
        builder.ToTable("roadmaps");
        builder.HasKey(roadmap => roadmap.Id);
        builder.Property(roadmap => roadmap.Id).HasColumnName("id");
        builder.Property(roadmap => roadmap.SubjectId).HasColumnName("subject_id").IsRequired();
        builder.Property(roadmap => roadmap.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(roadmap => roadmap.Description).HasColumnName("description");
        builder.HasOne<Subject>().WithMany().HasForeignKey(roadmap => roadmap.SubjectId).OnDelete(DeleteBehavior.Restrict);
    }
}
