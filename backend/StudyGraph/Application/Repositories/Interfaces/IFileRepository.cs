using StudyGraph.Domain.Entities;

namespace StudyGraph.Application.Repositories.Interfaces;

public interface IFileRepository
{
    Task<IReadOnlyList<NoteFile>> GetByNoteIdAsync(
        Guid noteId,
        CancellationToken cancellationToken);

    Task<NoteFile?> GetByIdAsync(
        Guid noteId,
        Guid fileId,
        CancellationToken cancellationToken);

    Task<bool> IsUsedByAnotherNoteAsync(
        Guid fileId,
        Guid noteId,
        CancellationToken cancellationToken);

    void Add(FileAsset file);
    void Add(NoteFile noteFile);

    void Delete(NoteFile noteFile);
    void Delete(FileAsset file);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}