using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using StudyGraph.Application.Events;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Application.Graph.Services.Implementations;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Infrastructure.Persistence.Repositories.Implementations;

public sealed class GraphTopicRepository(AppDbContext context, ITopicCompletionOutbox outbox, TimeProvider clock) : IGraphTopicRepository
{
    public Task<Topic?> FindTopicAsync(Guid id, CancellationToken ct) => context.Topics.SingleOrDefaultAsync(x => x.Id == id, ct);
    public async Task<IReadOnlyList<Topic>> ListTopicsAsync(Guid id, CancellationToken ct) =>
        await context.Topics.AsNoTracking().Where(x => x.RoadmapId == id).OrderBy(x => x.Title).ThenBy(x => x.Id).ToListAsync(ct);
    public async Task<IReadOnlyList<TopicDependency>> ListLinksAsync(Guid id, CancellationToken ct) =>
        await context.TopicDependencies.AsNoTracking().Where(x => x.RoadmapId == id).ToListAsync(ct);

    public async Task<RoadmapGraphData> GetGraphAsync(Guid roadmapId, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var topics = await ListTopicsAsync(roadmapId, ct);
        var links = await ListLinksAsync(roadmapId, ct);
        await transaction.CommitAsync(ct);
        return new RoadmapGraphData(topics, links);
    }

    public async Task<bool> AddTopicAsync(Topic topic, CancellationToken ct)
    {
        context.Topics.Add(topic);
        return await TrySaveAsync(ct);
    }

    public Task<bool> UpdateTopicAsync(Topic topic, CancellationToken ct) => TrySaveAsync(ct);

    public async Task<TopicStatusUpdateResult> UpdateLeafStatusAsync(Topic topic, StudyStatus status, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockRoadmapAsync(topic.RoadmapId, ct);
        await context.Entry(topic).ReloadAsync(ct);
        if (context.Entry(topic).State == EntityState.Detached) return TopicStatusUpdateResult.NotFound;
        if (await context.TopicDependencies.AnyAsync(link => link.RoadmapId == topic.RoadmapId && link.PrerequisiteTopicId == topic.Id, ct))
            return TopicStatusUpdateResult.HasChildren;
        if (topic.StudyStatus == status) return TopicStatusUpdateResult.Updated;

        var ownerId = await context.Roadmaps.Where(roadmap => roadmap.Id == topic.RoadmapId)
            .Join(context.Subjects, roadmap => roadmap.SubjectId, subject => subject.Id, (_, subject) => subject.OwnerUserId)
            .SingleOrDefaultAsync(ct);
        if (ownerId == Guid.Empty) return TopicStatusUpdateResult.NotFound;

        topic.StudyStatus = status;
        if (status == StudyStatus.Completed)
            outbox.Enqueue(TopicCompleted.Create(ownerId, topic.Id, topic.RoadmapId, clock.GetUtcNow()));
        if (!await TrySaveAsync(ct)) return TopicStatusUpdateResult.NotFound;
        await transaction.CommitAsync(ct);
        return TopicStatusUpdateResult.Updated;
    }

    public async Task<bool> DeleteTopicAsync(Topic topic, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockRoadmapAsync(topic.RoadmapId, ct);
        if (await context.Notes.AnyAsync(note => note.TopicId == topic.Id, ct)) return false;
        context.Topics.Remove(topic);
        if (!await TrySaveAsync(ct)) return false;
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<TopicHierarchyResult> AddLinkAsync(TopicDependency link, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockRoadmapAsync(link.RoadmapId, ct);
        var topics = await ListTopicsAsync(link.RoadmapId, ct);
        var links = await ListLinksAsync(link.RoadmapId, ct);
        var result = new TopicHierarchyValidator().Validate(link, topics, links);
        if (!result.IsValid) return result;
        context.TopicDependencies.Add(link);
        if (!await TrySaveAsync(ct)) return new(TopicHierarchyError.TopicNotFound);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<bool> DeleteLinkAsync(TopicDependency link, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockRoadmapAsync(link.RoadmapId, ct);
        var existing = await context.TopicDependencies.SingleOrDefaultAsync(x => x.RoadmapId == link.RoadmapId && x.TopicId == link.TopicId && x.PrerequisiteTopicId == link.PrerequisiteTopicId, ct);
        if (existing is null) return false;
        context.TopicDependencies.Remove(existing);
        if (!await TrySaveAsync(ct)) return false;
        await transaction.CommitAsync(ct);
        return true;
    }

    private Task LockRoadmapAsync(Guid id, CancellationToken ct) =>
        context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 0))", ct);

    private async Task<bool> TrySaveAsync(CancellationToken ct)
    {
        try { await context.SaveChangesAsync(ct); return true; }
        catch (DbUpdateConcurrencyException) { return false; }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.UniqueViolation }) { return false; }
    }
}
