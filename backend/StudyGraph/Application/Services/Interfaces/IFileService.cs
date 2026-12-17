using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.DTOs.Responses;

namespace StudyGraph.Application.Services.Interfaces;

public interface IFileService
{
    Task<FileResponse> UploadAsync(
        Guid topicId,
        Guid noteId,
        UploadFileRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<FileResponse>> GetByNoteIdAsync(
        Guid topicId,
        Guid noteId,
        CancellationToken cancellationToken);

    Task<(Stream Content, FileResponse File)?> DownloadAsync(
        Guid topicId,
        Guid noteId,
        Guid fileId,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        Guid topicId,
        Guid noteId,
        Guid fileId,
        CancellationToken cancellationToken);
}