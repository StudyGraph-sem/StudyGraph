using StudyGraph.Application.Events;
namespace StudyGraph.Application.Services.Interfaces;

public interface ITopicCompletedProcessor
{
    Task<bool> ProcessAsync(TopicCompleted message, CancellationToken cancellationToken);
}
