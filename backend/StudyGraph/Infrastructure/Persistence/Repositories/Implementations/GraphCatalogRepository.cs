using Microsoft.EntityFrameworkCore;
using Npgsql;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Infrastructure.Persistence.Repositories.Implementations;

public sealed class GraphCatalogRepository(AppDbContext context) : IGraphCatalogRepository
{
    public async Task<IReadOnlyList<Subject>> ListSubjectsAsync(Guid[] ownerIds, bool isAdmin, CancellationToken cancellationToken)
    {
        var query = context.Subjects.AsNoTracking();
        if (!isAdmin)
            query = query.Where(subject => subject.Visibility == SubjectVisibility.Public || ownerIds.Contains(subject.OwnerUserId));
        return await query.OrderBy(subject => subject.Title).ThenBy(subject => subject.Id).ToListAsync(cancellationToken);
    }

    public Task<Subject?> FindSubjectAsync(Guid subjectId, CancellationToken cancellationToken) =>
        context.Subjects.SingleOrDefaultAsync(subject => subject.Id == subjectId, cancellationToken);

    public async Task<bool> AddSubjectAsync(Subject subject, CancellationToken cancellationToken)
    {
        context.Subjects.Add(subject);
        return await TrySaveAsync(cancellationToken);
    }

    public async Task<bool> DeleteSubjectAsync(Subject subject, CancellationToken cancellationToken)
    {
        context.Subjects.Remove(subject);
        return await TrySaveAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Roadmap>> ListRoadmapsAsync(Guid subjectId, CancellationToken cancellationToken) =>
        await context.Roadmaps.AsNoTracking().Where(roadmap => roadmap.SubjectId == subjectId)
            .OrderBy(roadmap => roadmap.Title).ThenBy(roadmap => roadmap.Id).ToListAsync(cancellationToken);

    public Task<Roadmap?> FindRoadmapAsync(Guid roadmapId, CancellationToken cancellationToken) =>
        context.Roadmaps.SingleOrDefaultAsync(roadmap => roadmap.Id == roadmapId, cancellationToken);

    public async Task<bool> AddRoadmapAsync(Roadmap roadmap, CancellationToken cancellationToken)
    {
        context.Roadmaps.Add(roadmap);
        return await TrySaveAsync(cancellationToken);
    }

    public async Task<bool> DeleteRoadmapAsync(Roadmap roadmap, CancellationToken cancellationToken)
    {
        context.Roadmaps.Remove(roadmap);
        return await TrySaveAsync(cancellationToken);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
        await context.SaveChangesAsync(cancellationToken);

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return false;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
