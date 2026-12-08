using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Mappings;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.Graph.Services.Implementations;
namespace StudyGraph.Application.Services.Implementations;

public sealed class StatisticsService(IReportRepository repository, TimeProvider clock, IProgressService progressService) : IStatisticsService
{
    public async Task<StatisticsResponse?> GetAsync(Guid userId, CancellationToken cancellationToken, Guid? roadmapId = null)
    {
        var source = await repository.ReadAsync(userId, cancellationToken, roadmapId);
        if (source is null) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var tasks = source.Value.Tasks.Select(task => StudyTaskMapping.ToResponse(task, now)).ToArray();
        return Calculate(userId, tasks, now, source.Value.Learning);
    }
    public StatisticsResponse Calculate(Guid userId, IReadOnlyList<StudyTaskResponse> tasks, DateTime generatedAt, IReadOnlyList<LearningRoadmapSnapshot>? learning = null)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        if (userId == Guid.Empty || tasks.Any(task => task.UserId != userId))
            throw new ArgumentException("Tasks must belong to the requested user.", nameof(tasks));
        var completed = tasks.Count(task => task.Status == StudyTaskStatus.Completed);
        var upcoming = tasks.Where(task => task.Status != StudyTaskStatus.Completed && task.DueAt >= generatedAt)
            .OrderBy(task => task.DueAt).ThenBy(task => task.Id).Take(5).ToArray();
        var taskStatistics = new TaskStatisticsResponse(tasks.Count, completed, tasks.Count - completed,
            tasks.Count(task => task.IsOverdue), upcoming);
        var learningStatistics = new LearningStatisticsResponse(false,
            "У вас пока нет личных роадмапов. Создайте роадмап или скопируйте доступный предмет для своего обучения.",
            null, null, null, null, null, null);
        if (learning is { Count: > 0 }) learningStatistics = CalculateLearning(userId, learning);
        return new(userId, generatedAt, taskStatistics, learningStatistics);
    }

    private LearningStatisticsResponse CalculateLearning(Guid userId, IReadOnlyList<LearningRoadmapSnapshot> snapshots)
    {
        var completion = new TopicCompletionCalculator();
        var roadmaps = snapshots.Select(source =>
        {
            var completed = completion.Calculate(source.RoadmapId, source.Topics, source.Links).CompletedTopics
                .Where(item => item.Value).Select(item => item.Key).ToArray();
            var progress = progressService.CalculateWeightedProgress(userId,
                new UserRoadmapProgressSnapshot(userId, source.RoadmapId, source.Topics, completed));
            return (Source: source, Progress: progress);
        }).ToArray();
        var subjects = roadmaps.GroupBy(item => item.Source.SubjectId).Select(group => new LearningScopeProgressResponse(
            group.Key, group.First().Source.SubjectTitle, group.Sum(item => item.Progress.TotalTopicCount),
            group.Sum(item => item.Progress.CompletedTopicCount),
            Percentage(group.Sum(item => item.Progress.CompletedWeight), group.Sum(item => item.Progress.TotalWeight)))).ToArray();
        var totalTopics = roadmaps.Sum(item => item.Progress.TotalTopicCount);
        var completedTopics = roadmaps.Sum(item => item.Progress.CompletedTopicCount);
        return new LearningStatisticsResponse(true, null, totalTopics, completedTopics, totalTopics - completedTopics,
            Percentage(roadmaps.Sum(item => item.Progress.CompletedWeight), roadmaps.Sum(item => item.Progress.TotalWeight)),
            subjects, roadmaps.Select(item => new LearningScopeProgressResponse(item.Source.RoadmapId, item.Source.RoadmapTitle,
                item.Progress.TotalTopicCount, item.Progress.CompletedTopicCount, item.Progress.Percentage)).ToArray());
    }

    private static decimal Percentage(decimal completedWeight, decimal totalWeight) =>
        totalWeight == 0 ? 0 : Math.Clamp(completedWeight / totalWeight * 100m, 0m, 100m);
}
