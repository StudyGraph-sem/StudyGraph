namespace StudyGraph.Application.DTOs.Responses;

public sealed record ProgressHistoryEventResponse(
    Guid EventId,
    Guid TopicId,
    Guid RoadmapId,
    DateTimeOffset OccurredAt,
    int Version);

public sealed record ProgressHistoryResponse(
    IReadOnlyList<ProgressHistoryEventResponse> Items,
    long TotalCount,
    int Page,
    int PageSize);
