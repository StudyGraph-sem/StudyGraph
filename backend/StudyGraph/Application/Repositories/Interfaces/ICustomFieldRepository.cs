using StudyGraph.Domain.Entities;

namespace StudyGraph.Application.Repositories.Interfaces;

public interface ICustomFieldRepository
{
    // Definitions
    Task<CustomFieldDefinition?> GetDefinitionByIdAsync(
        Guid topicId,
        Guid id,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CustomFieldDefinition>> GetDefinitionsByTopicIdAsync(
        Guid topicId,
        CancellationToken cancellationToken);

    void Add(CustomFieldDefinition definition);

    void Delete(CustomFieldDefinition definition);

    // Values
    Task<CustomFieldValue?> GetValueAsync(
        Guid noteId,
        Guid customFieldDefinitionId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CustomFieldValue>> GetValuesByNoteIdAsync(
        Guid noteId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Note>> GetNotesByFieldValueAsync(
        Guid topicId,
        Guid customFieldDefinitionId,
        string value,
        CancellationToken cancellationToken);

    void Add(CustomFieldValue value);

    void Delete(CustomFieldValue value);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}