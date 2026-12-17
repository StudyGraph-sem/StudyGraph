using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Events;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Messaging;
using StudyGraph.Infrastructure.MongoDB;

namespace StudyGraph.AuthTests;

public sealed partial class MessagingTests
{
    private string MongoDatabaseName => "studygraph_history_test_" + testId;
    private MongoClient? mongoClient;
    private IMongoDatabase mongoDatabase = null!;
    private ProgressHistoryRepository history = null!;

    private void UseMongoHistory()
    {
        var config = new ConfigurationBuilder().AddUserSecrets<Program>().AddEnvironmentVariables().Build();
        var settings = MongoClientSettings.FromConnectionString(config["MongoDb:ConnectionString"]);
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(2);
        mongoClient = new MongoClient(settings);
        mongoDatabase = mongoClient.GetDatabase(MongoDatabaseName);
        history = new ProgressHistoryRepository(mongoDatabase);
        handler.Inner = new TopicCompletedHandler(history, NullLogger<TopicCompletedHandler>.Instance);
    }

    private async Task DisposeMongoHistoryAsync()
    {
        if (mongoClient is null) return;
        await mongoClient.DropDatabaseAsync(MongoDatabaseName);
        history.Dispose();
        mongoClient.Dispose();
    }

    [Fact]
    public async Task MongoHistoryStoresEventAndDatabaseRejectsDuplicateIdentifier()
    {
        UseMongoHistory();
        var message = Message();
        Assert.True(await history.SaveAsync(message, CancellationToken.None));
        Assert.False(await history.SaveAsync(message, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() => history.SaveAsync(message with { TopicId = Guid.NewGuid() }, CancellationToken.None));
        var collection = mongoDatabase.GetCollection<ProgressHistoryDocument>("progress_history");
        var document = await collection.Find(item => item.EventId == message.EventId).SingleAsync();
        Assert.Equal(message.UserId, document.UserId);
        Assert.Equal(message.TopicId, document.TopicId);
        Assert.Equal(message.RoadmapId, document.RoadmapId);
        Assert.Equal(message.OccurredAt.ToUnixTimeMilliseconds(), new DateTimeOffset(document.OccurredAt).ToUnixTimeMilliseconds());
        var error = await Assert.ThrowsAsync<MongoWriteException>(() => collection.InsertOneAsync(document));
        Assert.Equal(ServerErrorCategory.DuplicateKey, error.WriteError.Category);
        using var indexes = await collection.Indexes.ListAsync();
        Assert.Contains(await indexes.ToListAsync(), index => index["name"] == "user_history_by_time");
        Assert.Equal(1, (await history.GetAsync(message.UserId, 1, 20, CancellationToken.None)).TotalCount);
    }

    [Fact]
    public async Task MongoHistorySortsPaginatesAndSeparatesUsers()
    {
        UseMongoHistory();
        var message = Message();
        var latest = message with { EventId = Guid.NewGuid(), OccurredAt = message.OccurredAt.AddHours(1) };
        var oldest = message with { EventId = Guid.NewGuid(), OccurredAt = message.OccurredAt.AddHours(-1) };
        foreach (var item in new[] { message, oldest, latest, Message() })
            await history.SaveAsync(item, CancellationToken.None);
        var first = await history.GetAsync(message.UserId, 1, 2, CancellationToken.None);
        var second = await history.GetAsync(message.UserId, 2, 2, CancellationToken.None);
        Assert.Equal(3, first.TotalCount);
        Assert.Equal(new[] { latest.EventId, message.EventId }, first.Items.Select(item => item.EventId));
        Assert.Equal(oldest.EventId, Assert.Single(second.Items).EventId);
        Assert.Empty((await history.GetAsync(Guid.NewGuid(), 1, 20, CancellationToken.None)).Items);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => history.GetAsync(message.UserId, 0, 20, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => history.GetAsync(message.UserId, 1, 101, CancellationToken.None));
    }

    [Fact]
    public async Task MongoHistoryConcurrentDeliveriesCreateOneDocument()
    {
        UseMongoHistory();
        var message = Message();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => history.SaveAsync(message, CancellationToken.None)));
        Assert.Equal(1, results.Count(inserted => inserted));
        Assert.Equal(1, (await history.GetAsync(message.UserId, 1, 20, CancellationToken.None)).TotalCount);
    }

    [Fact]
    public async Task MongoHistoryApiRequiresJwtAndCannotSelectAnotherUser()
    {
        UseMongoHistory();
        var message = Message();
        await history.SaveAsync(message, CancellationToken.None);
        await history.SaveAsync(Message(), CancellationToken.None);
        using var anonymous = AuthenticatedClient(null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/progress/history")).StatusCode);
        using var owner = AuthenticatedClient(message.UserId);
        var response = await owner.GetAsync("/api/progress/history?page=1&pageSize=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var page = (await response.Content.ReadFromJsonAsync<ProgressHistoryResponse>())!;
        Assert.Equal(message.EventId, Assert.Single(page.Items).EventId);
        Assert.Equal(1, page.TotalCount);
        using var other = AuthenticatedClient(Guid.NewGuid(), "Admin");
        var ownHistory = await other.GetFromJsonAsync<ProgressHistoryResponse>($"/api/progress/history?userId={message.UserId}");
        Assert.Empty(ownHistory!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/api/progress/history?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/api/progress/history?page=0")).StatusCode);
    }

    [Fact]
    public async Task MongoHistoryApiReturnsSafeUnavailableResponse()
    {
        using var owner = AuthenticatedClient(Guid.NewGuid());
        await using var unavailable = application!.WithWebHostBuilder(host =>
            host.UseSetting("MongoDb:ConnectionString", "mongodb://127.0.0.1:1/?directConnection=true"));
        using var http = unavailable.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        http.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
        var response = await http.GetAsync("/api/progress/history");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("5", Assert.Single(response.Headers.GetValues("Retry-After")));
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("127.0.0.1", body);
        Assert.DoesNotContain("Exception", body);
    }

    [Fact]
    public async Task MongoHistoryReceivesRealCompletionThroughRabbitMqOnce()
    {
        UseMongoHistory();
        var graph = await PersonalGraph();
        using var http = AuthenticatedClient(graph.OwnerId);
        Assert.Equal(HttpStatusCode.OK, (await SetStatus(http, graph.TopicId, "completed")).StatusCode);
        await StartConsumer();
        outboxWorker = services.GetRequiredService<OutboxWorker>();
        await outboxWorker.StartAsync(CancellationToken.None);
        await WaitUntil(async () => await ProcessedCount() == 1);
        var page = await history.GetAsync(graph.OwnerId, 1, 20, CancellationToken.None);
        var item = Assert.Single(page.Items);
        Assert.Equal(graph.TopicId, item.TopicId);
        Assert.Equal(graph.RoadmapId, item.RoadmapId);
        await using var context = Context();
        var payload = (await context.Set<OutboxMessage>().SingleAsync()).Payload;
        await client.PublishAsync(System.Text.Json.JsonSerializer.Deserialize<TopicCompleted>(payload)!, CancellationToken.None);
        await WaitUntil(async () =>
        {
            await using var channel = await client.OpenChannelAsync(CancellationToken.None);
            return await channel.MessageCountAsync(options.Queue) == 0;
        });
        Assert.Equal(1, (await history.GetAsync(graph.OwnerId, 1, 20, CancellationToken.None)).TotalCount);
        Assert.Equal(1, handler.Invocations);
    }

    [Fact]
    public async Task MongoHistorySurvivesPostgresFailureAfterMongoInsert()
    {
        UseMongoHistory();
        var message = Message();
        await using (var context = Context())
            await context.Database.ExecuteSqlRawAsync("ALTER TABLE processed_topic_events ADD CONSTRAINT test_reject_receipts CHECK (false)");
        await using (var scope = services.CreateAsyncScope())
            await Assert.ThrowsAsync<DbUpdateException>(() => scope.ServiceProvider.GetRequiredService<ITopicCompletedProcessor>().ProcessAsync(message, CancellationToken.None));
        Assert.Equal(0, await ProcessedCount());
        Assert.Equal(1, (await history.GetAsync(message.UserId, 1, 20, CancellationToken.None)).TotalCount);
        await using (var context = Context())
            await context.Database.ExecuteSqlRawAsync("ALTER TABLE processed_topic_events DROP CONSTRAINT test_reject_receipts");
        await client.PublishAsync(message, CancellationToken.None);
        await StartConsumer();
        await WaitUntil(async () => await ProcessedCount() == 1);
        Assert.Equal(1, (await history.GetAsync(message.UserId, 1, 20, CancellationToken.None)).TotalCount);
    }

    [Fact]
    public async Task MongoHistoryWorkerRetriesAfterTemporaryMongoOutage()
    {
        UseMongoHistory();
        await using var proxy = new MongoConnectionProxy();
        var config = new ConfigurationBuilder().AddUserSecrets<Program>().AddEnvironmentVariables().Build();
        var settings = MongoClientSettings.FromConnectionString(config["MongoDb:ConnectionString"]);
        settings.Server = new MongoServerAddress("127.0.0.1", proxy.Port);
        settings.DirectConnection = true;
        settings.ServerSelectionTimeout = TimeSpan.FromMilliseconds(200);
        settings.ConnectTimeout = TimeSpan.FromMilliseconds(200);
        settings.HeartbeatInterval = TimeSpan.FromMilliseconds(500);
        using var interruptedClient = new MongoClient(settings);
        using var interruptedHistory = new ProgressHistoryRepository(interruptedClient.GetDatabase(MongoDatabaseName));
        handler.Inner = new TopicCompletedHandler(interruptedHistory, NullLogger<TopicCompletedHandler>.Instance);
        options.RetryDelayMilliseconds = 500;
        options.ConsumerAttempts = 5;
        var message = Message();
        await client.PublishAsync(message, CancellationToken.None);
        await StartConsumer();
        await WaitUntil(() => Task.FromResult(Volatile.Read(ref handler.InnerFailures) > 0));
        Assert.Equal(0, await ProcessedCount());
        proxy.AllowConnections = true;
        await WaitUntil(async () => await ProcessedCount() == 1);
        Assert.InRange(handler.Invocations, 2, options.ConsumerAttempts);
        Assert.Equal(1, (await history.GetAsync(message.UserId, 1, 20, CancellationToken.None)).TotalCount);
        Assert.Equal(0u, await DeadCount());
    }

    private sealed class MongoConnectionProxy : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stopping = new();
        private readonly ConcurrentBag<Task> connections = [];
        private readonly Task accepting;
        public volatile bool AllowConnections;
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public MongoConnectionProxy()
        {
            listener.Start();
            accepting = AcceptAsync();
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (!stopping.IsCancellationRequested)
                {
                    var incoming = await listener.AcceptTcpClientAsync(stopping.Token);
                    if (!AllowConnections) { incoming.Dispose(); continue; }
                    connections.Add(ForwardAsync(incoming));
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
        }

        private async Task ForwardAsync(TcpClient incoming)
        {
            using (incoming)
            using (var outgoing = new TcpClient())
            {
                try
                {
                    await outgoing.ConnectAsync("127.0.0.1", 27017, stopping.Token);
                    using var relay = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
                    var upload = incoming.GetStream().CopyToAsync(outgoing.GetStream(), relay.Token);
                    var download = outgoing.GetStream().CopyToAsync(incoming.GetStream(), relay.Token);
                    await Task.WhenAny(upload, download);
                    await relay.CancelAsync();
                    await Task.WhenAll(upload, download);
                }
                catch (Exception error) when (error is IOException or SocketException or OperationCanceledException) { }
            }
        }

        public async ValueTask DisposeAsync()
        {
            await stopping.CancelAsync();
            await accepting;
            listener.Stop();
            await Task.WhenAll(connections);
            stopping.Dispose();
        }
    }
}
