namespace StudyGraph.Domain.Entities;

public sealed class ProcessedTopicEvent
{
    public Guid EventId { get; set; }
    public string PayloadHash { get; set; } = "";
    public DateTime ProcessedAt { get; set; }
}
