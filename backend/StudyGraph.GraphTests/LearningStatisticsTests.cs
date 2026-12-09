using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Domain.Entities;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.GraphTests;

public sealed class LearningStatisticsTests
{
    private readonly Guid userId = Guid.NewGuid();

    private sealed class Repository : IReportRepository
    {
        public Task<(ReportUserResponse User, IReadOnlyList<StudyTask> Tasks, IReadOnlyList<LearningRoadmapSnapshot> Learning)?> ReadAsync(Guid userId, CancellationToken cancellationToken, Guid? roadmapId = null) =>
            Task.FromResult<(ReportUserResponse, IReadOnlyList<StudyTask>, IReadOnlyList<LearningRoadmapSnapshot>)?>(null);
    }

    private static LearningRoadmapSnapshot Snapshot(Guid subjectId, params (decimal Weight, bool Completed)[] values)
    {
        var roadmapId = Guid.NewGuid();
        var topics = values.Select(value => new Topic
        {
            Id = Guid.NewGuid(), RoadmapId = roadmapId, Title = "Тема", ImportanceWeight = value.Weight,
            StudyStatus = value.Completed ? StudyStatus.Completed : StudyStatus.NotStarted
        }).ToArray();
        return new(subjectId, "Предмет", roadmapId, "Роадмап", topics, []);
    }

    private LearningStatisticsResponse Calculate(params LearningRoadmapSnapshot[] sources) =>
        new StatisticsService(new Repository(), TimeProvider.System, new ProgressService())
            .Calculate(userId, [], DateTime.UtcNow, sources).Learning;

    [Fact]
    public void AggregatesWeightsRatherThanAveragingPercentages()
    {
        var subjectId = Guid.NewGuid();
        var learning = Calculate(Snapshot(subjectId, (1m, true)), Snapshot(subjectId, (9m, false)));
        Assert.True(learning.IsAvailable);
        Assert.Equal(10m, learning.Percentage);
        Assert.Equal(10m, Assert.Single(learning.Subjects!).Percentage);
        Assert.Equal(1, learning.CompletedTopics);
        Assert.Equal(2, learning.TotalTopics);
    }

    [Fact]
    public void UsesGraphCompletionRulesForParents()
    {
        var source = Snapshot(Guid.NewGuid(), (2m, false), (3m, true));
        source = source with { Links = [new TopicDependency
        {
            RoadmapId = source.RoadmapId, PrerequisiteTopicId = source.Topics[0].Id, TopicId = source.Topics[1].Id
        }] };
        Assert.Equal(100m, Calculate(source).Percentage);
        Assert.Equal(2, Calculate(source).CompletedTopics);
    }

    [Fact]
    public void EmptyRoadmapIsZeroButMissingRoadmapHasNoPercentage()
    {
        Assert.Equal(0m, Calculate(Snapshot(Guid.NewGuid())).Percentage);
        Assert.Null(Calculate().Percentage);
        Assert.False(Calculate().IsAvailable);
    }

    [Fact]
    public void RejectsInvalidGraphWeights()
    {
        Assert.Throws<ArgumentException>(() => Calculate(Snapshot(Guid.NewGuid(), (0m, false))));
    }
}
