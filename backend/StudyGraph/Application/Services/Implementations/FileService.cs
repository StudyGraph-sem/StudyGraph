using Microsoft.Extensions.Options;
using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Storage;

namespace StudyGraph.Application.Services.Implementations;

public sealed class FileService(
    IFileRepository fileRepository,
    INoteRepository noteRepository,
    IFileStorage fileStorage,
    IOptions<FileUploadOptions> uploadOptions) : IFileService
{
    private readonly FileUploadOptions _uploadOptions = uploadOptions.Value;
    public async Task<FileResponse> UploadAsync(
        Guid topicId,
        Guid noteId,
        UploadFileRequest request,
        CancellationToken cancellationToken)
    {
        var note = await noteRepository.GetByIdAsync(
            topicId, noteId, cancellationToken);

        if (note is null)
            throw new KeyNotFoundException("Note not found.");
        
        if (string.IsNullOrWhiteSpace(request.ContentType))
            throw new ArgumentException("Content type is required.");

        if (string.IsNullOrWhiteSpace(request.FileName) ||
            request.FileName.Length > 255)
            throw new ArgumentException("Invalid file name.");

        if (!_uploadOptions.AllowedContentTypes.Contains(
                request.ContentType,
                StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("File type is not allowed.");

        if (request.SizeBytes <= 0)
            throw new ArgumentException("File is empty.");

        if (request.Content.Length != request.SizeBytes)
            throw new ArgumentException("File size does not match.");

        var objectName = $"{Guid.NewGuid()}";

        var file = await fileStorage.UploadAsync(
            request.Content,
            objectName,
            request.FileName,
            request.ContentType,
            request.SizeBytes,
            cancellationToken);

        try
        {
            fileRepository.Add(file);
            fileRepository.Add(new NoteFile
            {
                Id = Guid.NewGuid(),
                NoteId = noteId,
                FileId = file.Id
            });

            await fileRepository.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await fileStorage.DeleteAsync(objectName, cancellationToken);
            throw;
        }

        return MapToResponse(file);
    }

    public async Task<IReadOnlyList<FileResponse>> GetByNoteIdAsync(
        Guid topicId,
        Guid noteId,
        CancellationToken cancellationToken)
    {
        var note = await noteRepository.GetByIdAsync(
            topicId, noteId, cancellationToken);

        if (note is null)
            throw new KeyNotFoundException("Note not found.");

        var files = await fileRepository.GetByNoteIdAsync(
            noteId, cancellationToken);

        return files.Select(x => MapToResponse(x.File)).ToList();
    }

    public async Task<(Stream Content, FileResponse File)?> DownloadAsync(
        Guid topicId,
        Guid noteId,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var note = await noteRepository.GetByIdAsync(
            topicId, noteId, cancellationToken);

        if (note is null)
            throw new KeyNotFoundException("Note not found.");

        var noteFile = await fileRepository.GetByIdAsync(
            noteId, fileId, cancellationToken);

        if (noteFile is null)
            return null;

        var content = await fileStorage.DownloadAsync(
            noteFile.File.StorageKey, cancellationToken);

        return (content, MapToResponse(noteFile.File));
    }

    public async Task DeleteAsync(
        Guid topicId,
        Guid noteId,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var note = await noteRepository.GetByIdAsync(
            topicId, noteId, cancellationToken);

        if (note is null)
            throw new KeyNotFoundException("Note not found.");

        var noteFile = await fileRepository.GetByIdAsync(
            noteId, fileId, cancellationToken);

        if (noteFile is null)
            throw new KeyNotFoundException("File not found.");

        var isUsedElsewhere = await fileRepository.IsUsedByAnotherNoteAsync(
            fileId, noteId, cancellationToken);

        if (!isUsedElsewhere)
        {
            await fileStorage.DeleteAsync(
                noteFile.File.StorageKey, cancellationToken);
        }

        fileRepository.Delete(noteFile);

        if (!isUsedElsewhere)
        {
            fileRepository.Delete(noteFile.File);
        }

        await fileRepository.SaveChangesAsync(cancellationToken);
    }

    private static FileResponse MapToResponse(FileAsset file) =>
        new(
            file.Id,
            file.FileName,
            file.ContentType,
            file.SizeBytes,
            file.CreatedAt);
}