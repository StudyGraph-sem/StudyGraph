using StudyGraph.Application.DTOs.Responses;
namespace StudyGraph.Application.Services.Interfaces;

public interface IReportService
{
    Task<ProgressReportResponse?> GetAsync(Guid userId, CancellationToken cancellationToken, Guid? roadmapId = null);
}
