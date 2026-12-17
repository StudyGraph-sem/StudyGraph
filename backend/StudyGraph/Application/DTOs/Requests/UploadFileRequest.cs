namespace StudyGraph.Application.DTOs.Requests;

public sealed record UploadFileRequest(
    Stream Content,
    string FileName,
    string ContentType,
    long SizeBytes);