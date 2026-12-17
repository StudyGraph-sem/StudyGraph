using System.Security.Claims;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Application.Graph.Repositories.Interfaces;

public enum RoadmapCopyError { None, NotFound, Forbidden }

public sealed record RoadmapCopyResult(RoadmapCopyError Error, Subject? Subject = null, Roadmap? Roadmap = null);

public interface IRoadmapCopyRepository
{
    Task<RoadmapCopyResult> CopyAsync(Guid roadmapId, Guid ownerId, ClaimsPrincipal user, Guid? shareToken, CancellationToken ct);
}
