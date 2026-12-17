using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.Events;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Persistence;
namespace StudyGraph.Infrastructure.Messaging;

public sealed class OutboxDispatcher(AppDbContext context, ITopicCompletedPublisher publisher, RabbitMqOptions options,
    TimeProvider clock, ILogger<OutboxDispatcher> logger)
{
    public async Task<bool> DispatchNextAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var rows = await context.Set<OutboxMessage>().FromSqlInterpolated($"""
            SELECT * FROM outbox_messages
            WHERE "PublishedAt" IS NULL AND "FailedAt" IS NULL AND "NextAttemptAt" <= {now}
            ORDER BY "CreatedAt", "Id" LIMIT 1 FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);
        var row = rows.SingleOrDefault();
        if (row is null) return false;
        row.Attempts++;
        try
        {
            if (row.EventType != TopicCompleted.EventType) throw new InvalidDataException("Unsupported outbox event.");
            var message = JsonSerializer.Deserialize<TopicCompleted>(row.Payload) ?? throw new InvalidDataException("Empty outbox event.");
            if (message.EventId != row.Id) throw new InvalidDataException("Outbox identifier mismatch.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await publisher.PublishAsync(message, timeout.Token);
            row.PublishedAt = clock.GetUtcNow().UtcDateTime;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            if (row.Attempts >= options.MaxPublishAttempts || error is JsonException or InvalidDataException or ArgumentException)
                row.FailedAt = clock.GetUtcNow().UtcDateTime;
            else row.NextAttemptAt = clock.GetUtcNow().UtcDateTime.AddSeconds(Math.Min(60, Math.Pow(2, row.Attempts)));
            logger.LogWarning("Outbox {EventId} attempt {Attempt} failed ({ErrorType})", row.Id, row.Attempts, error.GetType().Name);
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
