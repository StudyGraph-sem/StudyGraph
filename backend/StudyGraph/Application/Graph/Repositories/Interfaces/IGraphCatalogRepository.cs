using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Application.Graph.Repositories.Interfaces;

public interface IGraphCatalogRepository
{
    Task<IReadOnlyList<Subject>> ListSubjectsAsync(Guid[] ownerIds, bool isAdmin, CancellationToken cancellationToken);
    Task<Subject?> FindSubjectAsync(Guid subjectId, CancellationToken cancellationToken);
    Task<bool> AddSubjectAsync(Subject subject, CancellationToken cancellationToken);
    Task<bool> DeleteSubjectAsync(Subject subject, CancellationToken cancellationToken);
    Task<IReadOnlyList<Roadmap>> ListRoadmapsAsync(Guid subjectId, CancellationToken cancellationToken);
    Task<Roadmap?> FindRoadmapAsync(Guid roadmapId, CancellationToken cancellationToken);
    Task<bool> AddRoadmapAsync(Roadmap roadmap, CancellationToken cancellationToken);
    Task<bool> DeleteRoadmapAsync(Roadmap roadmap, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
