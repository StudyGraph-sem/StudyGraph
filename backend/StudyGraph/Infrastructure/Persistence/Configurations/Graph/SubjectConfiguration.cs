using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StudyGraph.Domain.Entities;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Infrastructure.Persistence.Configurations.Graph;

public sealed class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> builder)
    {
        builder.ToTable("subjects");
        builder.HasKey(subject => subject.Id);
        builder.Property(subject => subject.Id).HasColumnName("id");
        builder.Property(subject => subject.OwnerUserId).HasColumnName("owner_user_id").IsRequired();
        builder.Property(subject => subject.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(subject => subject.Description).HasColumnName("description");
        builder.Property(subject => subject.Visibility).HasColumnName("visibility").HasColumnType("subject_visibility").IsRequired();
        builder.Property(subject => subject.ShareToken).HasColumnName("share_token");
        builder.HasIndex(subject => subject.ShareToken).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(subject => subject.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
