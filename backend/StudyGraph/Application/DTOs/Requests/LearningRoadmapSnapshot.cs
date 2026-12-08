using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Application.DTOs.Requests;

public sealed record LearningRoadmapSnapshot(
    Guid SubjectId, string SubjectTitle, Guid RoadmapId, string RoadmapTitle,
    IReadOnlyList<Topic> Topics, IReadOnlyList<TopicDependency> Links);
