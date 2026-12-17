using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using StudyGraph.Domain.Entities;
using StudyGraph.Domain.Entities.Graph;
using StudyGraph.Infrastructure.Persistence;

namespace StudyGraph.GraphTests;

public class GraphPersistenceModelTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=studygraph_model_test;Username=test")
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public void SubjectsAndRoadmapsMapOwnershipAndFields()
    {
        using var context = CreateContext();
        var subject = context.Model.FindEntityType(typeof(Subject))!;
        var roadmap = context.Model.FindEntityType(typeof(Roadmap))!;
        Assert.Equal("subjects", subject.GetTableName());
        Assert.Equal("roadmaps", roadmap.GetTableName());
        Assert.Equal(200, subject.FindProperty(nameof(Subject.Title))!.GetMaxLength());
        Assert.Equal("subject_visibility", subject.FindProperty(nameof(Subject.Visibility))!.GetColumnType());
        Assert.True(subject.GetIndexes().Single(index => index.Properties.Select(property => property.Name).SequenceEqual([nameof(Subject.ShareToken)])).IsUnique);
        Assert.Contains(subject.GetForeignKeys(), key => key.PrincipalEntityType.ClrType == typeof(User) && key.Properties.Single().Name == nameof(Subject.OwnerUserId));
        Assert.Contains(roadmap.GetForeignKeys(), key => key.PrincipalEntityType.ClrType == typeof(Subject) && key.Properties.Single().Name == nameof(Roadmap.SubjectId));
    }

    [Fact]
    public void TopicsMapStatusAndDecimalPrecision()
    {
        using var context = CreateContext();
        var topic = context.Model.FindEntityType(typeof(Topic))!;
        Assert.Equal("topics", topic.GetTableName());
        Assert.Equal(8, topic.FindProperty(nameof(Topic.ImportanceWeight))!.GetPrecision());
        Assert.Equal(2, topic.FindProperty(nameof(Topic.ImportanceWeight))!.GetScale());
        Assert.Equal(12, topic.FindProperty(nameof(Topic.PositionX))!.GetPrecision());
        Assert.Equal(3, topic.FindProperty(nameof(Topic.PositionX))!.GetScale());
        Assert.True(topic.FindProperty(nameof(Topic.PositionX))!.IsNullable);
        Assert.True(topic.FindProperty(nameof(Topic.PositionY))!.IsNullable);
        var converter = topic.FindProperty(nameof(Topic.StudyStatus))!.GetTypeMapping().Converter!;
        Assert.Equal("not_started", converter.ConvertToProvider(StudyStatus.NotStarted));
        Assert.Equal("in_progress", converter.ConvertToProvider(StudyStatus.InProgress));
        Assert.Equal("completed", converter.ConvertToProvider(StudyStatus.Completed));
        Assert.Equal(StudyStatus.InProgress, converter.ConvertFromProvider("in_progress"));
        Assert.Contains(topic.GetForeignKeys(), key => key.PrincipalEntityType.ClrType == typeof(Roadmap));
    }

    [Fact]
    public void LinksUseCompositeReferencesAndOneParentPerTopic()
    {
        using var context = CreateContext();
        var link = context.Model.FindEntityType(typeof(TopicDependency))!;
        Assert.Equal("topic_dependencies", link.GetTableName());
        Assert.Equal(new[] { nameof(TopicDependency.TopicId), nameof(TopicDependency.PrerequisiteTopicId) },
            link.FindPrimaryKey()!.Properties.Select(property => property.Name));
        Assert.Contains(link.GetIndexes(), index => index.IsUnique && index.Properties.Select(property => property.Name).SequenceEqual([nameof(TopicDependency.TopicId)]));
        var topicReferences = link.GetForeignKeys().Where(key => key.PrincipalEntityType.ClrType == typeof(Topic)).ToArray();
        Assert.Equal(2, topicReferences.Length);
        Assert.All(topicReferences, key =>
        {
            Assert.Equal(new[] { nameof(Topic.RoadmapId), nameof(Topic.Id) }, key.PrincipalKey.Properties.Select(property => property.Name));
            Assert.Equal(nameof(TopicDependency.RoadmapId), key.Properties[0].Name);
            Assert.Equal(DeleteBehavior.Cascade, key.DeleteBehavior);
        });
    }
}
