using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.DTOs.Requests;
namespace StudyGraph.Application.Services.Interfaces;

public interface IStatisticsService
{
    Task<StatisticsResponse?> GetAsync(Guid userId, CancellationToken cancellationToken, Guid? roadmapId = null);
    StatisticsResponse Calculate(Guid userId, IReadOnlyList<StudyTaskResponse> tasks, DateTime generatedAt, IReadOnlyList<LearningRoadmapSnapshot>? learning = null);
}
