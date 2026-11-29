using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Application.Graph.Access;

public sealed record TopicAccessContext(
    Guid TopicId,
    Guid RoadmapId,
    Guid SubjectId,
    Guid OwnerUserId,
    SubjectVisibility Visibility,
    Guid? ShareToken
);
