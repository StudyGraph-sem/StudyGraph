using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Infrastructure.Persistence.Repositories.Implementations;

public sealed class FileRepository(AppDbContext context) : IFileRepository
{
    public async Task<IReadOnlyList<NoteFile>> GetByNoteIdAsync(
        Guid noteId,
        CancellationToken cancellationToken)
    {
        return await context.NoteFiles
            .AsNoTracking()
            .Include(x => x.File)
            .Where(x => x.NoteId == noteId)
            .OrderBy(x => x.File.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<NoteFile?> GetByIdAsync(
        Guid noteId,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        return context.NoteFiles
            .Include(x => x.File)
            .SingleOrDefaultAsync(
                x => x.NoteId == noteId && x.FileId == fileId,
                cancellationToken);
    }

    public Task<bool> IsUsedByAnotherNoteAsync(
        Guid fileId,
        Guid noteId,
        CancellationToken cancellationToken)
    {
        return context.NoteFiles
            .AnyAsync(
                x => x.FileId == fileId && x.NoteId != noteId,
                cancellationToken);
    }

    public void Add(FileAsset file) => context.FileAssets.Add(file);

    public void Add(NoteFile noteFile) => context.NoteFiles.Add(noteFile);

    public void Delete(NoteFile noteFile) => context.NoteFiles.Remove(noteFile);

    public void Delete(FileAsset file) => context.FileAssets.Remove(file);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        context.SaveChangesAsync(cancellationToken);
}