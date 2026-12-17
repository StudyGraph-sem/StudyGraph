using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Mappings;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;
namespace StudyGraph.Application.Services.Implementations;

public sealed class ReportService(IReportRepository repository, IStatisticsService statistics, TimeProvider clock) : IReportService
{
    public async Task<ProgressReportResponse?> GetAsync(Guid userId, CancellationToken cancellationToken, Guid? roadmapId = null)
    {
        var source = await repository.ReadAsync(userId, cancellationToken, roadmapId);
        if (source is null) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var tasks = source.Value.Tasks.Select(task => StudyTaskMapping.ToResponse(task, now)).ToArray();
        var report = ProgressReportMapping.ToResponse(source.Value.User, tasks, statistics.Calculate(userId, tasks, now, source.Value.Learning));
        var scopeTitle = roadmapId.HasValue
            ? $"{source.Value.Learning[0].SubjectTitle} / {source.Value.Learning[0].RoadmapTitle}"
            : source.Value.Learning.Count == 0 ? null : string.Join(", ", source.Value.Learning.Select(item => item.SubjectTitle).Distinct());
        return report with
        {
            Title = roadmapId.HasValue ? "Отчёт о прогрессе по роадмапу" : report.Title,
            ScopeTitle = scopeTitle,
            RoadmapId = roadmapId
        };
    }
}
