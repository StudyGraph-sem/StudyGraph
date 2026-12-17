namespace StudyGraph.Domain.Entities;

public class CustomFieldValue
{
    public Guid Id { get; set; }
    public Guid CustomFieldDefinitionId { get; set; }
    public Guid NoteId { get; set; }
    public required string Value { get; set; }
}