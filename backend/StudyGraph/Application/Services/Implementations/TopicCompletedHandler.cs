using StudyGraph.Application.Events;
using StudyGraph.Application.Services.Interfaces;
namespace StudyGraph.Application.Services.Implementations;

public sealed class TopicCompletedHandler(ILogger<TopicCompletedHandler> logger) : ITopicCompletedHandler
{
    public Task HandleAsync(TopicCompleted message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        message.Validate();
        logger.LogInformation("TopicCompleted {EventId} accepted; history storage is not configured", message.EventId);
        return Task.CompletedTask;
    }
}
