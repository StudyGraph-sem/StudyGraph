using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Infrastructure.Persistence.Configurations;

public class FileAssetConfiguration : IEntityTypeConfiguration<FileAsset>
{
    public void Configure(EntityTypeBuilder<FileAsset> builder)
    {
        builder.ToTable("file_assets");
        builder.HasKey(n => n.Id);

        builder.Property(n => n.FileName)
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(n => n.ContentType)
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(n => n.SizeBytes)
            .IsRequired();

        builder.Property(n => n.CreatedAt)
            .IsRequired();

        builder.Property(n => n.StorageKey)
            .HasMaxLength(1024)
            .IsRequired();
        builder.HasIndex(n => n.StorageKey)
            .IsUnique();
    }
}