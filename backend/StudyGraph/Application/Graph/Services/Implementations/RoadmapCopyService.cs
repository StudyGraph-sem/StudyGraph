using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Application.Graph.Services.Implementations;

public sealed record RoadmapCopy(Roadmap Roadmap, IReadOnlyList<Topic> Topics, IReadOnlyList<TopicDependency> Links);

public sealed class RoadmapCopyService
{
    public RoadmapCopy Copy(Roadmap source, IReadOnlyCollection<Topic> topics, IReadOnlyCollection<TopicDependency> links, Guid targetSubjectId)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(topics);
        ArgumentNullException.ThrowIfNull(links);
        if (targetSubjectId == Guid.Empty) throw new ArgumentException("Target subject is required.", nameof(targetSubjectId));
        _ = new TopicCompletionCalculator().Calculate(source.Id, topics, links);

        var roadmap = new Roadmap { Id = Guid.NewGuid(), SubjectId = targetSubjectId, Title = source.Title, Description = source.Description };
        var topicIds = topics.ToDictionary(topic => topic.Id, _ => Guid.NewGuid());
        var copiedTopics = topics.Select(topic => new Topic
        {
            Id = topicIds[topic.Id], RoadmapId = roadmap.Id, Title = topic.Title,
            Description = topic.Description, ImportanceWeight = topic.ImportanceWeight,
            PositionX = topic.PositionX, PositionY = topic.PositionY, Level = topic.Level,
            StudyStatus = StudyStatus.NotStarted
        }).ToArray();
        var copiedLinks = links.Select(link => new TopicDependency
        {
            RoadmapId = roadmap.Id, TopicId = topicIds[link.TopicId], PrerequisiteTopicId = topicIds[link.PrerequisiteTopicId]
        }).ToArray();
        return new RoadmapCopy(roadmap, copiedTopics, copiedLinks);
    }
}
