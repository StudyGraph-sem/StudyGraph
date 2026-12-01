using StudyGraph.Application.Events;
namespace StudyGraph.Application.Services.Interfaces;

public interface ITopicCompletedPublisher
{
    Task PublishAsync(TopicCompleted message, CancellationToken cancellationToken);
}
