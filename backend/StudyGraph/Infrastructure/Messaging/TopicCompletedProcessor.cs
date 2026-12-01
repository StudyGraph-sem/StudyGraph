using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.Events;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Persistence;
namespace StudyGraph.Infrastructure.Messaging;

public sealed class TopicCompletedProcessor(AppDbContext context, ITopicCompletedHandler handler, TimeProvider clock) : ITopicCompletedProcessor
{
    public async Task<bool> ProcessAsync(TopicCompleted message, CancellationToken cancellationToken)
    {
        message.Validate();
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(message)));
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({message.EventId.ToString()}, 0))", cancellationToken);
        var existing = await context.Set<ProcessedTopicEvent>().AsNoTracking().SingleOrDefaultAsync(x => x.EventId == message.EventId, cancellationToken);
        if (existing is not null)
        {
            if (existing.PayloadHash != hash) throw new InvalidDataException("EventId was reused with different contents.");
            return false;
        }
        await handler.HandleAsync(message, cancellationToken);
        context.Set<ProcessedTopicEvent>().Add(new() {
            EventId = message.EventId, PayloadHash = hash, ProcessedAt = clock.GetUtcNow().UtcDateTime
        });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
