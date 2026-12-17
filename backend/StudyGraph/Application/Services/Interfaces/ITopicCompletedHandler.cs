using StudyGraph.Application.Events;
namespace StudyGraph.Application.Services.Interfaces;

public interface ITopicCompletedHandler
{
    Task HandleAsync(TopicCompleted message, CancellationToken cancellationToken);
}
