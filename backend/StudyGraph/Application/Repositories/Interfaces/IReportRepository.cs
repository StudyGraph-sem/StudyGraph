using StudyGraph.Domain.Entities;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.DTOs.Requests;
namespace StudyGraph.Application.Repositories.Interfaces;

public interface IReportRepository
{
    Task<(ReportUserResponse User, IReadOnlyList<StudyTask> Tasks, IReadOnlyList<LearningRoadmapSnapshot> Learning)?> ReadAsync(Guid userId, CancellationToken cancellationToken, Guid? roadmapId = null);
}
