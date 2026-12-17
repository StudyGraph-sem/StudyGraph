using Microsoft.EntityFrameworkCore;
using StudyGraph.Domain.Entities;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Infrastructure.Persistence;

public class AppDbContext : DbContext
{
    public AppDbContext(
        DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<StudyTask> StudyTasks => Set<StudyTask>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<FileAsset> FileAssets => Set<FileAsset>();
    public DbSet<NoteFile> NoteFiles => Set<NoteFile>();
    public DbSet<CustomFieldDefinition> CustomFieldDefinitions => Set<CustomFieldDefinition>();
    public DbSet<CustomFieldValue> CustomFieldValues => Set<CustomFieldValue>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Roadmap> Roadmaps => Set<Roadmap>();
    public DbSet<Topic> Topics => Set<Topic>();
    public DbSet<TopicDependency> TopicDependencies => Set<TopicDependency>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseNpgsql(options => options.MapEnum<SubjectVisibility>("subject_visibility"));
    }

    protected override void OnModelCreating(
        ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(AppDbContext).Assembly);
    }
}
