using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Infrastructure.Persistence.Repositories.Implementations;

public sealed class CustomFieldRepository(AppDbContext context) : ICustomFieldRepository
{
    // Definitions

    public Task<CustomFieldDefinition?> GetDefinitionByIdAsync(Guid topicId, Guid id, CancellationToken cancellationToken) =>
        context.CustomFieldDefinitions
            .SingleOrDefaultAsync(
                x => x.TopicId == topicId && x.Id == id,
                cancellationToken);

    public async Task<IReadOnlyList<CustomFieldDefinition>> GetDefinitionsByTopicIdAsync(Guid topicId, CancellationToken cancellationToken) =>
        await context.CustomFieldDefinitions
            .AsNoTracking()
            .Where(x => x.TopicId == topicId)
            .OrderBy(x => x.Title)
            .ToListAsync(cancellationToken);

    // Values

    public Task<CustomFieldValue?> GetValueAsync(Guid noteId,Guid customFieldDefinitionId,CancellationToken cancellationToken) =>
        context.CustomFieldValues
            .SingleOrDefaultAsync(
                x => x.NoteId == noteId &&
                     x.CustomFieldDefinitionId == customFieldDefinitionId,
                cancellationToken);

    public async Task<IReadOnlyList<CustomFieldValue>> GetValuesByNoteIdAsync(Guid noteId,CancellationToken cancellationToken) =>
        await context.CustomFieldValues
            .AsNoTracking()
            .Where(x => x.NoteId == noteId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Note>> GetNotesByFieldValueAsync(Guid topicId, Guid customFieldDefinitionId, string value, CancellationToken cancellationToken) =>
        await (
            from fieldValue in context.CustomFieldValues.AsNoTracking()
            join note in context.Notes.AsNoTracking()
                on fieldValue.NoteId equals note.Id
            where note.TopicId == topicId &&
                  fieldValue.CustomFieldDefinitionId == customFieldDefinitionId &&
                  fieldValue.Value == value
            select note
        ).ToListAsync(cancellationToken);

    public void Add(CustomFieldDefinition definition) =>
        context.CustomFieldDefinitions.Add(definition);

    public void Add(CustomFieldValue value) =>
        context.CustomFieldValues.Add(value);

    public void Delete(CustomFieldDefinition definition) =>
        context.CustomFieldDefinitions.Remove(definition);

    public void Delete(CustomFieldValue value) =>
        context.CustomFieldValues.Remove(value);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        context.SaveChangesAsync(cancellationToken);
}