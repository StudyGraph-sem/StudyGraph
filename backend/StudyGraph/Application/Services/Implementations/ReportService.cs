using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Mappings;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;
namespace StudyGraph.Application.Services.Implementations;

public sealed class ReportService(IReportRepository repository, IStatisticsService statistics, TimeProvider clock) : IReportService
{
    public async Task<ProgressReportResponse?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var source = await repository.ReadAsync(userId, cancellationToken);
        if (source is null) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var tasks = source.Value.Tasks.Select(task => StudyTaskMapping.ToResponse(task, now)).ToArray();
        var report = ProgressReportMapping.ToResponse(source.Value.User, tasks, statistics.Calculate(userId, tasks, now, source.Value.Learning));
        return report with { ScopeTitle = source.Value.Learning.Count == 0 ? null : string.Join(", ", source.Value.Learning.Select(item => item.SubjectTitle).Distinct()) };
    }
}
