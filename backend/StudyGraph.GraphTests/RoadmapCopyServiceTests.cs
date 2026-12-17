using StudyGraph.Application.Graph.Services.Implementations;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.GraphTests;

public class RoadmapCopyServiceTests
{
    [Fact]
    public void CopiesStructureWithNewIdsAndResetsProgress()
    {
        var source = new Roadmap { Id = Guid.NewGuid(), SubjectId = Guid.NewGuid(), Title = "Backend", Description = "Description" };
        var root = new Topic { Id = Guid.NewGuid(), RoadmapId = source.Id, Title = "Root", ImportanceWeight = 2, Level = 1, PositionX = 4, PositionY = -5, StudyStatus = StudyStatus.Completed };
        var child = new Topic { Id = Guid.NewGuid(), RoadmapId = source.Id, Title = "Child", ImportanceWeight = 3, Level = 2, Description = "Details", StudyStatus = StudyStatus.InProgress };
        var link = new TopicDependency { RoadmapId = source.Id, PrerequisiteTopicId = root.Id, TopicId = child.Id };
        var target = Guid.NewGuid();
        var copy = new RoadmapCopyService().Copy(source, [root, child], [link], target);

        Assert.NotEqual(source.Id, copy.Roadmap.Id);
        Assert.Equal(target, copy.Roadmap.SubjectId);
        Assert.Equal(source.Title, copy.Roadmap.Title);
        Assert.Equal(source.Description, copy.Roadmap.Description);
        var copiedRoot = Assert.Single(copy.Topics, topic => topic.Title == "Root");
        var copiedChild = Assert.Single(copy.Topics, topic => topic.Title == "Child");
        Assert.NotEqual(root.Id, copiedRoot.Id);
        Assert.NotEqual(child.Id, copiedChild.Id);
        Assert.All(copy.Topics, topic => { Assert.Equal(copy.Roadmap.Id, topic.RoadmapId); Assert.Equal(StudyStatus.NotStarted, topic.StudyStatus); });
        Assert.Equal(root.Level, copiedRoot.Level);
        Assert.Equal(root.PositionX, copiedRoot.PositionX);
        Assert.Equal(root.PositionY, copiedRoot.PositionY);
        Assert.Equal(child.ImportanceWeight, copiedChild.ImportanceWeight);
        Assert.Equal(child.Description, copiedChild.Description);
        var copiedLink = Assert.Single(copy.Links);
        Assert.Equal(copy.Roadmap.Id, copiedLink.RoadmapId);
        Assert.Equal(copiedRoot.Id, copiedLink.PrerequisiteTopicId);
        Assert.Equal(copiedChild.Id, copiedLink.TopicId);
        copiedChild.Title = "Changed";
        Assert.Equal("Child", child.Title);
        Assert.Equal(StudyStatus.Completed, root.StudyStatus);
    }

    [Fact]
    public void CopiesEmptyRoadmap()
    {
        var source = new Roadmap { Id = Guid.NewGuid(), SubjectId = Guid.NewGuid(), Title = "Empty" };
        var copy = new RoadmapCopyService().Copy(source, [], [], Guid.NewGuid());
        Assert.Empty(copy.Topics);
        Assert.Empty(copy.Links);
        Assert.False(new TopicCompletionCalculator().Calculate(copy.Roadmap.Id, copy.Topics, copy.Links).IsRoadmapCompleted);
    }
}
