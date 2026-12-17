namespace StudyGraph.Application.DTOs.Responses;

public sealed record CustomFieldValueResponse(
    Guid Id,
    Guid CustomFieldDefinitionId,
    Guid NoteId,
    string Value
    );