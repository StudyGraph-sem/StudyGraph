using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.Repositories.Interfaces;

namespace StudyGraph.Infrastructure.Persistence.Repositories.Implementations;

public sealed class TopicAccessRepository(AppDbContext context) : ITopicAccessRepository
{
    public Task<TopicAccessContext?> FindByTopicIdAsync(Guid topicId, CancellationToken cancellationToken)
    {
        return (from topic in context.Topics.AsNoTracking()
                join roadmap in context.Roadmaps.AsNoTracking() on topic.RoadmapId equals roadmap.Id
                join subject in context.Subjects.AsNoTracking() on roadmap.SubjectId equals subject.Id
                where topic.Id == topicId
                select new TopicAccessContext(
                    topic.Id,
                    roadmap.Id,
                    subject.Id,
                    subject.OwnerUserId,
                    subject.Visibility,
                    subject.ShareToken
                )).SingleOrDefaultAsync(cancellationToken);
    }
}
