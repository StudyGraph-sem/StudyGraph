using System.ComponentModel.DataAnnotations;
using System.Globalization;
using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Application.Services.Implementations;

public sealed class CustomFieldService(ICustomFieldRepository repository, INoteRepository noteRepository) : ICustomFieldService
{
    public async Task<CustomFieldDefinitionResponse?> GetByIdAsync(Guid topicId, Guid id, CancellationToken cancellationToken)
    {
        var definition = await repository.GetDefinitionByIdAsync(topicId, id, cancellationToken);

        if (definition is null)
            return null;

        return new CustomFieldDefinitionResponse(
            definition.Id,
            definition.TopicId,
            definition.Title,
            definition.Type);
    }

    public async Task<IReadOnlyList<CustomFieldDefinitionResponse>> GetAllDefinitionByTopicIdAsync(Guid topicId, CancellationToken cancellationToken)
    {
        var definitions = await repository.GetDefinitionsByTopicIdAsync(topicId, cancellationToken);
        
        return definitions.Select(d => new CustomFieldDefinitionResponse(
            d.Id, 
            d.TopicId, 
            d.Title, 
            d.Type
        )).ToList();
    }

    public async Task<CustomFieldDefinitionResponse> CreateAsync(Guid topicId, CreateCustomFieldDefinitionRequest request, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Type))
            throw new ValidationException("Invalid custom field type.");

        var definition = new CustomFieldDefinition
        {
            Id = Guid.NewGuid(),
            TopicId = topicId,
            Title = request.Title,
            Type = request.Type
        };

        repository.Add(definition);
        await repository.SaveChangesAsync(cancellationToken);

        return new CustomFieldDefinitionResponse(
            definition.Id,
            definition.TopicId,
            definition.Title,
            definition.Type);
    }

    public async Task<CustomFieldDefinitionResponse?> UpdateAsync(Guid topicId, Guid id, UpdateCustomFieldDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        var definition = await repository.GetDefinitionByIdAsync(topicId, id, cancellationToken);
        
        if (definition is null)
            return null;
        if (!Enum.IsDefined(request.Type))
            throw new ValidationException("Invalid custom field type.");
        
        definition.Title = request.Title;
        definition.Type = request.Type;
        
        await repository.SaveChangesAsync(cancellationToken);
        return new CustomFieldDefinitionResponse(
                definition.Id,
                definition.TopicId,
                definition.Title,
                definition.Type);
    }

    public async Task<bool> DeleteDefinitionAsync(Guid topicId, Guid id, CancellationToken cancellationToken)
    {
        var definition = await repository.GetDefinitionByIdAsync(topicId, id, cancellationToken);
        
        if (definition is null)
            return false;
        
        repository.Delete(definition);
        await repository.SaveChangesAsync(cancellationToken);
        
        return true;
    }

    public async Task<IReadOnlyList<CustomFieldValueResponse>> GetValuesByNoteIdAsync(Guid noteId, CancellationToken cancellationToken)
    {
        var values = await repository.GetValuesByNoteIdAsync(noteId, cancellationToken);

        return values.Select(value => new CustomFieldValueResponse(
            value.Id,
            value.CustomFieldDefinitionId,
            value.NoteId,
            value.Value
        )).ToList();
    }

    public async Task<CustomFieldValueResponse?> SetValueAsync(Guid topicId, Guid noteId, Guid customFieldDefinitionId, SetCustomFieldValueRequest request,
        CancellationToken cancellationToken)
    {
        var note = await noteRepository.GetByIdAsync(
            topicId, noteId, cancellationToken);

        if (note is null)
            return null;

        var definition = await repository.GetDefinitionByIdAsync(
            topicId, customFieldDefinitionId, cancellationToken);

        if (definition is null)
            return null;

        var isValid = definition.Type switch
        {
            CustomFieldType.Text => true,
            CustomFieldType.Number => decimal.TryParse(
                request.Value,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out _),
            CustomFieldType.Boolean => bool.TryParse(request.Value, out _),
            _ => false
        };

        if (!isValid)
            throw new ValidationException("Value does not match the custom field type.");

        var existingValue = await repository.GetValueAsync(
            noteId, customFieldDefinitionId, cancellationToken);

        if (existingValue is null)
        {
            existingValue = new CustomFieldValue
            {
                Id = Guid.NewGuid(),
                NoteId = noteId,
                CustomFieldDefinitionId = customFieldDefinitionId,
                Value = request.Value
            };

            repository.Add(existingValue);
        }
        else
        {
            existingValue.Value = request.Value;
        }

        await repository.SaveChangesAsync(cancellationToken);

        return new CustomFieldValueResponse(
            existingValue.Id,
            existingValue.CustomFieldDefinitionId,
            existingValue.NoteId,
            existingValue.Value);
    }

    public async Task<bool> DeleteValueAsync(Guid topicId, Guid noteId, Guid customFieldDefinitionId, CancellationToken cancellationToken)
    {
        var note = await noteRepository.GetByIdAsync(
            topicId, noteId, cancellationToken);

        if (note is null)
            return false;

        var definition = await repository.GetDefinitionByIdAsync(
            topicId, customFieldDefinitionId, cancellationToken);

        if (definition is null)
            return false;

        var value = await repository.GetValueAsync(
            noteId, customFieldDefinitionId, cancellationToken);

        if (value is null)
            return false;

        repository.Delete(value);
        await repository.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<IReadOnlyList<NoteResponse>> GetNotesByFieldValueAsync(Guid topicId, Guid customFieldDefinitionId, string value, CancellationToken cancellationToken)
    {
        var definition = await repository.GetDefinitionByIdAsync(
            topicId,
            customFieldDefinitionId,
            cancellationToken);

        if (definition is null)
            return Array.Empty<NoteResponse>();
        
        var notes = await repository.GetNotesByFieldValueAsync(
            topicId,
            customFieldDefinitionId,
            value,
            cancellationToken);

        return notes.Select(note => new NoteResponse(
            note.Id,
            note.TopicId,
            note.Title,
            note.Content,
            note.CreatedAt,
            note.UpdatedAt
        )).ToList();
    }
}