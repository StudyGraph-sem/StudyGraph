using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Mappings;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
namespace StudyGraph.Application.Services.Implementations;

public sealed class StatisticsService(IReportRepository repository, TimeProvider clock) : IStatisticsService
{
    public async Task<StatisticsResponse?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var source = await repository.ReadAsync(userId, cancellationToken);
        if (source is null) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var tasks = source.Value.Tasks.Select(task => StudyTaskMapping.ToResponse(task, now)).ToArray();
        return Calculate(userId, tasks, now);
    }
    public StatisticsResponse Calculate(Guid userId, IReadOnlyList<StudyTaskResponse> tasks, DateTime generatedAt)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        if (userId == Guid.Empty || tasks.Any(task => task.UserId != userId))
            throw new ArgumentException("Tasks must belong to the requested user.", nameof(tasks));
        var completed = tasks.Count(task => task.Status == StudyTaskStatus.Completed);
        var upcoming = tasks.Where(task => task.Status != StudyTaskStatus.Completed && task.DueAt >= generatedAt)
            .OrderBy(task => task.DueAt).ThenBy(task => task.Id).Take(5).ToArray();
        var taskStatistics = new TaskStatisticsResponse(tasks.Count, completed, tasks.Count - completed,
            tasks.Count(task => task.IsOverdue), upcoming);
        var learning = new LearningStatisticsResponse(false,
            "Граф и личные статусы тем ещё не подключены к хранилищу. Прогресс по темам, предметам и роадмапам недоступен.",
            null, null, null, null, null, null);
        return new(userId, generatedAt, taskStatistics, learning);
    }
}
