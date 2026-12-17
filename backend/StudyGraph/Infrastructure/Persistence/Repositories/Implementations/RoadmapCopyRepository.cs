using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Application.Graph.Services.Implementations;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Infrastructure.Persistence.Repositories.Implementations;

public sealed class RoadmapCopyRepository(AppDbContext context, RoadmapCopyService copier) : IRoadmapCopyRepository
{
    public async Task<RoadmapCopyResult> CopyAsync(Guid roadmapId, Guid ownerId, ClaimsPrincipal user, Guid? shareToken, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var sourceRoadmap = await context.Roadmaps.AsNoTracking().SingleOrDefaultAsync(item => item.Id == roadmapId, ct);
        if (sourceRoadmap is null) return new(RoadmapCopyError.NotFound);
        var sourceSubject = await context.Subjects.AsNoTracking().SingleOrDefaultAsync(item => item.Id == sourceRoadmap.SubjectId, ct);
        if (sourceSubject is null) return new(RoadmapCopyError.NotFound);
        if (!SubjectAccessPolicy.CanRead(sourceSubject.OwnerUserId, sourceSubject.Visibility, sourceSubject.ShareToken, user, shareToken))
            return new(RoadmapCopyError.Forbidden);
        var topics = await context.Topics.AsNoTracking().Where(item => item.RoadmapId == roadmapId).ToListAsync(ct);
        var links = await context.TopicDependencies.AsNoTracking().Where(item => item.RoadmapId == roadmapId).ToListAsync(ct);
        var subject = new Subject { Id = Guid.NewGuid(), OwnerUserId = ownerId, Title = sourceSubject.Title, Description = sourceSubject.Description, Visibility = SubjectVisibility.Private };
        var copy = copier.Copy(sourceRoadmap, topics, links, subject.Id);
        context.Subjects.Add(subject);
        context.Roadmaps.Add(copy.Roadmap);
        context.Topics.AddRange(copy.Topics);
        context.TopicDependencies.AddRange(copy.Links);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(RoadmapCopyError.None, subject, copy.Roadmap);
    }
}
