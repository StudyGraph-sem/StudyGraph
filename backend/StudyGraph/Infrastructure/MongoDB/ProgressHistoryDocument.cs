using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace StudyGraph.Infrastructure.MongoDB;

public sealed class ProgressHistoryDocument
{
    [BsonId, BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid EventId { get; init; }

    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid UserId { get; init; }

    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid TopicId { get; init; }

    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid RoadmapId { get; init; }

    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime OccurredAt { get; init; }

    public int Version { get; init; }
    public string PayloadHash { get; init; } = "";
}
