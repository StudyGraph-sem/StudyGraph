namespace StudyGraph.Application.DTOs.Responses;

public sealed record FileResponse(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTime CreatedAt);