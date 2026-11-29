using StudyGraph.Domain.Entities;
using StudyGraph.Application.DTOs.Responses;
namespace StudyGraph.Application.Repositories.Interfaces;

public interface IReportRepository
{
    Task<(ReportUserResponse User, IReadOnlyList<StudyTask> Tasks)?> ReadAsync(Guid userId, CancellationToken cancellationToken);
}
