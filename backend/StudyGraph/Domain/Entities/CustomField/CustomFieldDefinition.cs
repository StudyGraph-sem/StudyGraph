namespace StudyGraph.Domain.Entities;

public class CustomFieldDefinition
{
    public Guid Id { get; set; }
    public Guid TopicId { get; set; }
    
    public required string Title { get; set; }
    public CustomFieldType Type { get; set; }
}