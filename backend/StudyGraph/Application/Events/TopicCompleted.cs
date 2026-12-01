namespace StudyGraph.Application.Events;

public sealed record TopicCompleted(Guid EventId, Guid UserId, Guid TopicId, Guid RoadmapId, DateTimeOffset OccurredAt, int Version = 1)
{
    public const string EventType = "topic-completed.v1";
    public static TopicCompleted Create(Guid userId, Guid topicId, Guid roadmapId, DateTimeOffset occurredAt)
    {
        var message = new TopicCompleted(Guid.NewGuid(), userId, topicId, roadmapId, occurredAt.ToUniversalTime());
        message.Validate();
        return message;
    }
    public void Validate()
    {
        if (Version != 1 || EventId == Guid.Empty || UserId == Guid.Empty || TopicId == Guid.Empty || RoadmapId == Guid.Empty ||
            OccurredAt == default || OccurredAt.Offset != TimeSpan.Zero)
            throw new ArgumentException("Invalid TopicCompleted v1 contract.");
    }
}
