using StudyGraph.Application.DTOs.Responses;
namespace StudyGraph.Application.Services.Interfaces;

public interface IStatisticsService
{
    Task<StatisticsResponse?> GetAsync(Guid userId, CancellationToken cancellationToken);
    StatisticsResponse Calculate(Guid userId, IReadOnlyList<StudyTaskResponse> tasks, DateTime generatedAt);
}
