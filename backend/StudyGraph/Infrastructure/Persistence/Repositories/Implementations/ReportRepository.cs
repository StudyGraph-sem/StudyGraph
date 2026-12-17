using System.Data;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.DTOs.Requests;
using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Domain.Entities;
namespace StudyGraph.Infrastructure.Persistence.Repositories.Implementations;

public sealed class ReportRepository(AppDbContext context) : IReportRepository
{
    public async Task<(ReportUserResponse User, IReadOnlyList<StudyTask> Tasks, IReadOnlyList<LearningRoadmapSnapshot> Learning)?> ReadAsync(Guid userId, CancellationToken cancellationToken, Guid? roadmapId = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var user = await context.Users.AsNoTracking().Where(x => x.Id == userId)
            .Select(x => new ReportUserResponse(x.Id, x.DisplayName)).SingleOrDefaultAsync(cancellationToken);
        if (user is null) return null;
        var tasks = await context.StudyTasks.AsNoTracking().Where(x => x.UserId == userId)
            .OrderBy(x => x.DueAt == null).ThenBy(x => x.DueAt).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        var roadmaps = await context.Roadmaps.AsNoTracking()
            .Where(roadmap => roadmapId == null || roadmap.Id == roadmapId)
            .Join(context.Subjects.Where(subject => subject.OwnerUserId == userId),
                roadmap => roadmap.SubjectId, subject => subject.Id,
                (roadmap, subject) => new { SubjectId = subject.Id, SubjectTitle = subject.Title, RoadmapId = roadmap.Id, RoadmapTitle = roadmap.Title })
            .OrderBy(item => item.SubjectTitle).ThenBy(item => item.RoadmapTitle).ThenBy(item => item.RoadmapId)
            .ToListAsync(cancellationToken);
        if (roadmapId.HasValue && roadmaps.Count == 0) return null;
        var roadmapIds = roadmaps.Select(item => item.RoadmapId).ToArray();
        var topics = await context.Topics.AsNoTracking().Where(topic => roadmapIds.Contains(topic.RoadmapId)).ToListAsync(cancellationToken);
        var links = await context.TopicDependencies.AsNoTracking().Where(link => roadmapIds.Contains(link.RoadmapId)).ToListAsync(cancellationToken);
        var topicsByRoadmap = topics.ToLookup(topic => topic.RoadmapId);
        var linksByRoadmap = links.ToLookup(link => link.RoadmapId);
        var learning = roadmaps.Select(item => new LearningRoadmapSnapshot(item.SubjectId, item.SubjectTitle,
            item.RoadmapId, item.RoadmapTitle, topicsByRoadmap[item.RoadmapId].ToArray(), linksByRoadmap[item.RoadmapId].ToArray())).ToArray();
        await transaction.CommitAsync(cancellationToken);
        return (user, tasks, learning);
    }
}
