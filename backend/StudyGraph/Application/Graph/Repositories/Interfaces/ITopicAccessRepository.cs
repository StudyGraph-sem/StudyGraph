using StudyGraph.Application.Graph.Access;

namespace StudyGraph.Application.Graph.Repositories.Interfaces;

public interface ITopicAccessRepository
{
    Task<TopicAccessContext?> FindByTopicIdAsync(Guid topicId, CancellationToken cancellationToken);
}
