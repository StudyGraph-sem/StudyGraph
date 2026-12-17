using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Application.Services.Interfaces;

public interface ICustomFieldService
{
    //Definitions
    Task<CustomFieldDefinitionResponse?> GetByIdAsync(Guid topicId, Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<CustomFieldDefinitionResponse>> GetAllDefinitionByTopicIdAsync(Guid topicId, CancellationToken cancellationToken);
    
    Task<CustomFieldDefinitionResponse> CreateAsync(Guid topicId, CreateCustomFieldDefinitionRequest request, CancellationToken cancellationToken);
    Task<CustomFieldDefinitionResponse?> UpdateAsync(Guid topicId, Guid id, UpdateCustomFieldDefinitionRequest request, CancellationToken cancellationToken);
    Task<bool> DeleteDefinitionAsync(Guid topicId, Guid id, CancellationToken cancellationToken);
    
    //Values
    Task<IReadOnlyList<CustomFieldValueResponse>> GetValuesByNoteIdAsync(Guid noteId, CancellationToken cancellationToken);
    Task<CustomFieldValueResponse?> SetValueAsync(Guid topicId, Guid noteId, Guid customDefinitionId, SetCustomFieldValueRequest request, CancellationToken cancellationToken);
    Task<bool> DeleteValueAsync(Guid topicId, Guid noteId, Guid customFieldDefinitionId, CancellationToken cancellationToken);
    
    //Filtration
    Task<IReadOnlyList<NoteResponse>> GetNotesByFieldValueAsync(Guid topicId, Guid customFieldDefinitionId, string value, CancellationToken cancellationToken);
}