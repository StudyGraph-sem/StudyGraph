using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Events;

namespace StudyGraph.Application.Repositories.Interfaces;

public interface IProgressHistoryRepository
{
    Task<bool> SaveAsync(TopicCompleted message, CancellationToken cancellationToken);
    Task<ProgressHistoryResponse> GetAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken);
}
