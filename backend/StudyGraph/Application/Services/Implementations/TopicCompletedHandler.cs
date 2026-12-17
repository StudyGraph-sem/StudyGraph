using StudyGraph.Application.Events;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;
namespace StudyGraph.Application.Services.Implementations;

public sealed class TopicCompletedHandler(IProgressHistoryRepository history, ILogger<TopicCompletedHandler> logger) : ITopicCompletedHandler
{
    public async Task HandleAsync(TopicCompleted message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        message.Validate();
        var inserted = await history.SaveAsync(message, cancellationToken);
        logger.LogInformation("TopicCompleted {EventId} history stored; inserted: {Inserted}", message.EventId, inserted);
    }
}
