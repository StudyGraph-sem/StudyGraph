using StudyGraph.Application.Graph.Services.Implementations;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Application.Graph.Repositories.Interfaces;

public enum TopicStatusUpdateResult
{
    Updated,
    NotFound,
    HasChildren
}

public sealed record RoadmapGraphData(IReadOnlyList<Topic> Topics, IReadOnlyList<TopicDependency> Links);

public interface IGraphTopicRepository
{
    Task<Topic?> FindTopicAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Topic>> ListTopicsAsync(Guid roadmapId, CancellationToken ct);
    Task<IReadOnlyList<TopicDependency>> ListLinksAsync(Guid roadmapId, CancellationToken ct);
    Task<RoadmapGraphData> GetGraphAsync(Guid roadmapId, CancellationToken ct);
    Task<bool> AddTopicAsync(Topic topic, CancellationToken ct);
    Task<bool> UpdateTopicAsync(Topic topic, CancellationToken ct);
    Task<TopicStatusUpdateResult> UpdateLeafStatusAsync(Topic topic, StudyStatus status, CancellationToken ct);
    Task<bool> DeleteTopicAsync(Topic topic, CancellationToken ct);
    Task<TopicHierarchyResult> AddLinkAsync(TopicDependency link, CancellationToken ct);
    Task<bool> DeleteLinkAsync(TopicDependency link, CancellationToken ct);
}
