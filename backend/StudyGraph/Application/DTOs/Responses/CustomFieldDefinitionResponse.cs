using StudyGraph.Domain.Entities;

namespace StudyGraph.Application.DTOs.Responses;

public sealed record CustomFieldDefinitionResponse(
    Guid Id,
    Guid TopicId,
    string Title,
    CustomFieldType Type
    );