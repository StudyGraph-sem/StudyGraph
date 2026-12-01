using System.Text.Json;
using StudyGraph.Application.Events;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Persistence;
namespace StudyGraph.Infrastructure.Messaging;

public sealed class TopicCompletionOutbox(AppDbContext context, TimeProvider clock) : ITopicCompletionOutbox
{
    public void Enqueue(TopicCompleted message)
    {
        message.Validate();
        var now = clock.GetUtcNow().UtcDateTime;
        context.Set<OutboxMessage>().Add(new OutboxMessage {
            Id = message.EventId, EventType = TopicCompleted.EventType,
            Payload = JsonSerializer.Serialize(message), CreatedAt = now,
            NextAttemptAt = now
        });
    }
}
