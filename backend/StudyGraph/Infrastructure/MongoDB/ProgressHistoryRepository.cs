using System.Security.Cryptography;
using System.Text.Json;
using MongoDB.Driver;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Events;
using StudyGraph.Application.Repositories.Interfaces;

namespace StudyGraph.Infrastructure.MongoDB;

public sealed class ProgressHistoryRepository(IMongoDatabase database) : IProgressHistoryRepository, IDisposable
{
    private readonly IMongoCollection<ProgressHistoryDocument> collection =
        database.GetCollection<ProgressHistoryDocument>("progress_history").WithWriteConcern(WriteConcern.WMajority);
    private readonly SemaphoreSlim indexLock = new(1, 1);
    private bool indexesCreated;

    public async Task<bool> SaveAsync(TopicCompleted message, CancellationToken cancellationToken)
    {
        message.Validate();
        await EnsureIndexesAsync(cancellationToken);
        var document = new ProgressHistoryDocument
        {
            EventId = message.EventId,
            UserId = message.UserId,
            TopicId = message.TopicId,
            RoadmapId = message.RoadmapId,
            OccurredAt = message.OccurredAt.UtcDateTime,
            Version = message.Version,
            PayloadHash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(message)))
        };
        try
        {
            await collection.InsertOneAsync(document, cancellationToken: cancellationToken);
            return true;
        }
        catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            var existing = await collection.Find(item => item.EventId == message.EventId).SingleAsync(cancellationToken);
            if (existing.PayloadHash != document.PayloadHash)
                throw new InvalidDataException("EventId was reused with different contents.");
            return false;
        }
    }

    public async Task<ProgressHistoryResponse> GetAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user identifier is required.", nameof(userId));
        if (page is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(page));
        if (pageSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(pageSize));
        await EnsureIndexesAsync(cancellationToken);
        var filter = Builders<ProgressHistoryDocument>.Filter.Eq(item => item.UserId, userId);
        var totalCount = await collection.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
        var documents = await collection.Find(filter)
            .SortByDescending(item => item.OccurredAt).ThenByDescending(item => item.EventId)
            .Skip((page - 1) * pageSize).Limit(pageSize).ToListAsync(cancellationToken);
        var items = documents.Select(item => new ProgressHistoryEventResponse(
            item.EventId, item.TopicId, item.RoadmapId, new DateTimeOffset(item.OccurredAt), item.Version)).ToArray();
        return new ProgressHistoryResponse(items, totalCount, page, pageSize);
    }

    private async Task EnsureIndexesAsync(CancellationToken cancellationToken)
    {
        await indexLock.WaitAsync(cancellationToken);
        try
        {
            if (indexesCreated) return;
            var keys = Builders<ProgressHistoryDocument>.IndexKeys.Ascending(item => item.UserId)
                .Descending(item => item.OccurredAt).Descending(item => item.EventId);
            await collection.Indexes.CreateOneAsync(new CreateIndexModel<ProgressHistoryDocument>(keys,
                new CreateIndexOptions { Name = "user_history_by_time" }), cancellationToken: cancellationToken);
            indexesCreated = true;
        }
        finally
        {
            indexLock.Release();
        }
    }

    public void Dispose() => indexLock.Dispose();
}
