using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;
using StudyGraph.Application.Events;
using StudyGraph.Application.Graph.DTOs.Responses;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Domain.Entities.Graph;
using StudyGraph.Infrastructure.Messaging;
using StudyGraph.Infrastructure.Persistence;

namespace StudyGraph.AuthTests;

public sealed partial class MessagingTests : IAsyncLifetime
{
    private readonly string testId = Guid.NewGuid().ToString("N");
    private string connectionString = "";
    private bool schemaCreated;
    private ServiceProvider services = null!;
    private RabbitMqOptions options = null!;
    private RabbitMqClient client = null!;
    private readonly CountingHandler handler = new();
    private TopicCompletedConsumer? consumer;
    private WebApplicationFactory<Program>? application;
    private readonly string jwtKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    private OutboxWorker? outboxWorker;
    private string Schema => "messaging_test_" + testId;

    public async Task InitializeAsync()
    {
        var config = new ConfigurationBuilder().AddUserSecrets<Program>().AddEnvironmentVariables().Build();
        var source = Environment.GetEnvironmentVariable("STUDYGRAPH_TEST_CONNECTION") ?? config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("A test PostgreSQL connection is required.");
        connectionString = new NpgsqlConnectionStringBuilder(source) { Database = "studygraph_messaging_tests", SearchPath = Schema }.ConnectionString;
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE SCHEMA {Schema}", connection);
            await command.ExecuteNonQueryAsync();
            schemaCreated = true;
        }
        await using (var context = Context()) await context.Database.MigrateAsync();
        options = config.GetSection("RabbitMq").Get<RabbitMqOptions>() ?? new();
        options.NamePrefix = "test-" + testId;
        options.MaxPublishAttempts = 2;
        options.RetryDelayMilliseconds = 30;
        options.Validate();
        var collection = new ServiceCollection();
        collection.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        collection.AddSingleton(options);
        collection.AddSingleton(TimeProvider.System);
        collection.AddDbContext<AppDbContext>(builder => builder.UseNpgsql(connectionString));
        collection.AddSingleton<RabbitMqClient>();
        collection.AddSingleton<ITopicCompletedPublisher>(provider => provider.GetRequiredService<RabbitMqClient>());
        collection.AddSingleton<ITopicCompletedHandler>(handler);
        collection.AddScoped<ITopicCompletedProcessor, TopicCompletedProcessor>();
        collection.AddScoped<ITopicCompletionOutbox, TopicCompletionOutbox>();
        collection.AddScoped<OutboxDispatcher>();
        collection.AddTransient<TopicCompletedConsumer>();
        collection.AddTransient<OutboxWorker>();
        services = collection.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        client = services.GetRequiredService<RabbitMqClient>();
        await using var channel = await client.OpenChannelAsync(CancellationToken.None);
    }
    public async Task DisposeAsync()
    {
        if (application is not null) await application.DisposeAsync();
        if (outboxWorker is not null)
        {
            await outboxWorker.StopAsync(new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token);
            outboxWorker.Dispose();
        }
        if (consumer is not null)
        {
            await consumer.StopAsync(new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token);
            consumer.Dispose();
        }
        if (client is not null)
        {
            await using var channel = await client.OpenChannelAsync(CancellationToken.None);
            await channel.QueueDeleteAsync(options.Queue, false, false);
            await channel.QueueDeleteAsync(options.DeadQueue, false, false);
            await channel.ExchangeDeleteAsync(options.Exchange);
            await channel.ExchangeDeleteAsync(options.DeadExchange);
        }
        if (services is not null) await services.DisposeAsync();
        if (schemaCreated)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP SCHEMA {Schema} CASCADE", connection);
            await command.ExecuteNonQueryAsync();
            NpgsqlConnection.ClearPool(connection);
        }
        await DisposeMongoHistoryAsync();
    }
    private AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);
    private static TopicCompleted Message() => TopicCompleted.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);
    private async Task Enqueue(TopicCompleted message)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITopicCompletionOutbox>().Enqueue(message);
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().SaveChangesAsync();
    }
    private async Task StartConsumer()
    {
        consumer = services.GetRequiredService<TopicCompletedConsumer>();
        await consumer.StartAsync(CancellationToken.None);
    }
    private async Task<int> ProcessedCount()
    {
        await using var context = Context();
        return await context.Set<ProcessedTopicEvent>().CountAsync();
    }
    private async Task WaitUntil(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (!await condition()) await Task.Delay(50, timeout.Token);
    }
    private async Task<uint> DeadCount()
    {
        await using var channel = await client.OpenChannelAsync(CancellationToken.None);
        return await channel.MessageCountAsync(options.DeadQueue);
    }
    [Fact]
    public async Task OutboxWorkerPublishesCommittedEventAndConsumerProcessesIt()
    {
        var message = Message();
        await Enqueue(message);
        await StartConsumer();
        outboxWorker = services.GetRequiredService<OutboxWorker>();
        await outboxWorker.StartAsync(CancellationToken.None);
        await WaitUntil(async () => await ProcessedCount() == 1);
        await using var context = Context();
        var row = await context.Set<OutboxMessage>().SingleAsync();
        Assert.NotNull(row.PublishedAt);
        Assert.Equal(1, handler.Invocations);
        Assert.Equal(message.EventId, (await context.Set<ProcessedTopicEvent>().SingleAsync()).EventId);
    }
    [Fact]
    public async Task FailedSaveAndRollbackCannotPublish()
    {
        await using (var scope = services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            scope.ServiceProvider.GetRequiredService<ITopicCompletionOutbox>().Enqueue(Message());
            context.StudyTasks.Add(new StudyTask { UserId = Guid.NewGuid(), Title = "Invalid foreign key", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }
        await using (var scope = services.CreateAsyncScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchNextAsync(CancellationToken.None));
        await using (var scope = services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await using var transaction = await context.Database.BeginTransactionAsync();
            scope.ServiceProvider.GetRequiredService<ITopicCompletionOutbox>().Enqueue(Message());
            await context.SaveChangesAsync();
            await using (var otherScope = services.CreateAsyncScope())
                Assert.False(await otherScope.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchNextAsync(CancellationToken.None));
            await transaction.RollbackAsync();
        }
        await using var verification = Context();
        Assert.Empty(await verification.Set<OutboxMessage>().ToListAsync());
        await using var channel = await client.OpenChannelAsync(CancellationToken.None);
        Assert.Equal(0u, await channel.MessageCountAsync(options.Queue));
    }
    [Fact]
    public async Task DuplicateDeliveryRunsHandlerOnlyOnce()
    {
        await StartConsumer();
        var message = Message();
        await client.PublishAsync(message, CancellationToken.None);
        await WaitUntil(async () => await ProcessedCount() == 1);
        await client.PublishAsync(message, CancellationToken.None);
        await client.PublishAsync(Message(), CancellationToken.None);
        await WaitUntil(async () => await ProcessedCount() == 2);
        Assert.Equal(2, handler.Invocations);
        Assert.Equal(0u, await DeadCount());
    }
    [Fact]
    public async Task ConcurrentProcessorsAreIdempotent()
    {
        var message = Message();
        await using var first = services.CreateAsyncScope();
        await using var second = services.CreateAsyncScope();
        var results = await Task.WhenAll(
            first.ServiceProvider.GetRequiredService<ITopicCompletedProcessor>().ProcessAsync(message, CancellationToken.None),
            second.ServiceProvider.GetRequiredService<ITopicCompletedProcessor>().ProcessAsync(message, CancellationToken.None));
        Assert.Single(results, value => value);
        Assert.Equal(1, handler.Invocations);
        Assert.Equal(1, await ProcessedCount());
    }
    [Fact]
    public async Task TemporaryFailureRetriesAndCommitsOnlySuccess()
    {
        handler.FailuresRemaining = 2;
        await StartConsumer();
        await client.PublishAsync(Message(), CancellationToken.None);
        await WaitUntil(async () => await ProcessedCount() == 1);
        Assert.Equal(3, handler.Invocations);
        Assert.Equal(0u, await DeadCount());
    }
    [Fact]
    public async Task PermanentFailureHasBoundedRetriesAndMovesToDeadQueue()
    {
        handler.FailuresRemaining = int.MaxValue;
        var message = Message();
        await StartConsumer();
        await client.PublishAsync(message, CancellationToken.None);
        await WaitUntil(async () => await DeadCount() == 1);
        Assert.Equal(options.ConsumerAttempts, handler.Invocations);
        Assert.Equal(0, await ProcessedCount());
        await using var channel = await client.OpenChannelAsync(CancellationToken.None);
        var delivery = await channel.BasicGetAsync(options.DeadQueue, false);
        Assert.Equal(message.EventId.ToString(), delivery!.BasicProperties.MessageId);
        await channel.BasicAckAsync(delivery.DeliveryTag, false);
    }
    [Fact]
    public async Task InvalidVersionAndPayloadAreNotRetried()
    {
        await StartConsumer();
        await using var channel = await client.OpenChannelAsync(CancellationToken.None);
        foreach (var body in new[] { Encoding.UTF8.GetBytes("not-json"), JsonSerializer.SerializeToUtf8Bytes(Message() with { Version = 2 }) })
            await channel.BasicPublishAsync(options.Exchange, TopicCompleted.EventType, true,
                new BasicProperties { Persistent = true, Type = TopicCompleted.EventType, MessageId = Guid.NewGuid().ToString() }, body);
        await WaitUntil(async () => await DeadCount() == 2);
        Assert.Equal(0, handler.Invocations);
    }
    [Fact]
    public async Task ReusedEventIdWithDifferentContentsIsDeadLettered()
    {
        var message = Message();
        await StartConsumer();
        await client.PublishAsync(message, CancellationToken.None);
        await WaitUntil(async () => await ProcessedCount() == 1);
        await client.PublishAsync(message with { TopicId = Guid.NewGuid() }, CancellationToken.None);
        await WaitUntil(async () => await DeadCount() == 1);
        Assert.Equal(1, handler.Invocations);
    }
    [Fact]
    public async Task ShutdownLeavesUnfinishedDeliveryForRestart()
    {
        handler.Block = true;
        await StartConsumer();
        await client.PublishAsync(Message(), CancellationToken.None);
        await WaitUntil(() => Task.FromResult(handler.Invocations > 0));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await consumer!.StopAsync(timeout.Token);
        consumer.Dispose();
        consumer = null;
        Assert.Equal(0, await ProcessedCount());
        handler.Block = false;
        await StartConsumer();
        await WaitUntil(async () => await ProcessedCount() == 1);
        Assert.Equal(2, handler.Invocations);
    }
    [Fact]
    public async Task OutboxRetriesAreBoundedAndFailedRowsRemainVisible()
    {
        var message = Message();
        await Enqueue(message);
        for (var attempt = 1; attempt <= options.MaxPublishAttempts; attempt++)
        {
            await using var scope = services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.Set<OutboxMessage>().ExecuteUpdateAsync(update => update.SetProperty(x => x.NextAttemptAt, DateTime.UtcNow.AddMinutes(-1)));
            var dispatcher = new OutboxDispatcher(context, new FailingPublisher(), options, TimeProvider.System,
                scope.ServiceProvider.GetRequiredService<ILogger<OutboxDispatcher>>());
            Assert.True(await dispatcher.DispatchNextAsync(CancellationToken.None));
        }
        await using var check = Context();
        var row = await check.Set<OutboxMessage>().SingleAsync();
        Assert.NotNull(row.FailedAt);
        Assert.Null(row.PublishedAt);
        Assert.Equal(2, row.Attempts);
        await using var finalScope = services.CreateAsyncScope();
        Assert.False(await finalScope.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchNextAsync(CancellationToken.None));
    }
    [Fact]
    public async Task ConcurrentDispatchersDoNotPublishSameRowTwice()
    {
        await Enqueue(Message());
        await using var first = services.CreateAsyncScope();
        await using var second = services.CreateAsyncScope();
        var results = await Task.WhenAll(
            first.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchNextAsync(CancellationToken.None),
            second.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchNextAsync(CancellationToken.None));
        Assert.Single(results, result => result);
        await using var channel = await client.OpenChannelAsync(CancellationToken.None);
        Assert.Equal(1u, await channel.MessageCountAsync(options.Queue));
    }
    [Fact]
    public async Task BrokerBoundsRepeatedRequeueAndRetainsPoisonMessage()
    {
        await client.PublishAsync(Message(), CancellationToken.None);
        await using var channel = await client.OpenChannelAsync(CancellationToken.None);
        var deliveries = 0;
        await WaitUntil(async () =>
        {
            if (await DeadCount() == 1) return true;
            var delivery = await channel.BasicGetAsync(options.Queue, false);
            if (delivery is not null)
            {
                deliveries++;
                await channel.BasicRejectAsync(delivery.DeliveryTag, true);
            }
            return false;
        });
        Assert.InRange(deliveries, 1, 7);
        Assert.Equal(0, handler.Invocations);
    }
    private HttpClient AuthenticatedClient(Guid? userId, string role = "User")
    {
        application ??= new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Development");
            host.ConfigureLogging(logging => logging.ClearProviders());
            host.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
            host.UseSetting("Jwt:Key", jwtKey);
            host.UseSetting("Jwt:Issuer", "StudyGraph");
            host.UseSetting("Jwt:Audience", "StudyGraph.Client");
            host.UseSetting("RabbitMq:Enabled", "false");
            host.UseSetting("MongoDb:DatabaseName", MongoDatabaseName);
        });
        var http = application.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        if (userId is Guid id)
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                ["Jwt:Key"] = jwtKey, ["Jwt:Issuer"] = "StudyGraph", ["Jwt:Audience"] = "StudyGraph.Client"
            }).Build();
            var (token, _) = new JwtTokenService(config).GenerateAccessToken(new User { Id = id, Email = "test@example.com", Role = role });
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return http;
    }
    private async Task<Guid> AddUser(string role = "User")
    {
        var id = Guid.NewGuid();
        await using var context = Context();
        context.Users.Add(new User { Id = id, Email = id + "@example.com", DisplayName = "Test user", PasswordHash = "not-used", Role = role, CreatedAt = DateTime.UtcNow });
        await context.SaveChangesAsync();
        return id;
    }
    private async Task<(Guid OwnerId, Guid TopicId, Guid RoadmapId)> PersonalGraph(bool parent = false)
    {
        var ownerId = await AddUser();
        var subjectId = Guid.NewGuid();
        var roadmapId = Guid.NewGuid();
        var topicId = Guid.NewGuid();
        await using var context = Context();
        context.Subjects.Add(new Subject { Id = subjectId, OwnerUserId = ownerId, Title = "Personal subject", Visibility = SubjectVisibility.Private });
        context.Roadmaps.Add(new Roadmap { Id = roadmapId, SubjectId = subjectId, Title = "Personal roadmap" });
        context.Topics.Add(new Topic { Id = topicId, RoadmapId = roadmapId, Title = "Personal topic", ImportanceWeight = 1, StudyStatus = StudyStatus.NotStarted });
        if (parent)
        {
            var childId = Guid.NewGuid();
            context.Topics.Add(new Topic { Id = childId, RoadmapId = roadmapId, Title = "Child", ImportanceWeight = 1, StudyStatus = StudyStatus.NotStarted });
            context.TopicDependencies.Add(new TopicDependency { RoadmapId = roadmapId, TopicId = childId, PrerequisiteTopicId = topicId });
        }
        await context.SaveChangesAsync();
        return (ownerId, topicId, roadmapId);
    }
    private static Task<HttpResponseMessage> SetStatus(HttpClient http, Guid topicId, string status) =>
        http.PatchAsJsonAsync($"/api/topics/{topicId}/status", new { studyStatus = status });
    [Fact]
    public async Task ConfirmedTopicCompletionTravelsFromHttpToConsumer()
    {
        var graph = await PersonalGraph();
        using var http = AuthenticatedClient(graph.OwnerId);
        Assert.Equal(HttpStatusCode.OK, (await SetStatus(http, graph.TopicId, "completed")).StatusCode);
        await using (var context = Context())
        {
            Assert.Equal(StudyStatus.Completed, (await context.Topics.SingleAsync()).StudyStatus);
            var row = await context.Set<OutboxMessage>().SingleAsync();
            Assert.Null(row.PublishedAt);
            var message = JsonSerializer.Deserialize<TopicCompleted>(row.Payload)!;
            Assert.Equal(graph.OwnerId, message.UserId);
            Assert.Equal(graph.TopicId, message.TopicId);
            Assert.Equal(graph.RoadmapId, message.RoadmapId);
        }
        await StartConsumer();
        outboxWorker = services.GetRequiredService<OutboxWorker>();
        await outboxWorker.StartAsync(CancellationToken.None);
        await WaitUntil(async () => await ProcessedCount() == 1);
        await using var check = Context();
        Assert.NotNull((await check.Set<OutboxMessage>().SingleAsync()).PublishedAt);
        Assert.Equal(1, handler.Invocations);
    }
    [Fact]
    public async Task RepeatedCompletionIsNoopButReopenedTopicCreatesNewEvent()
    {
        var graph = await PersonalGraph();
        using var http = AuthenticatedClient(graph.OwnerId);
        foreach (var status in new[] { "completed", "completed", "in_progress", "completed", "completed" })
            Assert.Equal(HttpStatusCode.OK, (await SetStatus(http, graph.TopicId, status)).StatusCode);
        await using var context = Context();
        var events = await context.Set<OutboxMessage>().ToListAsync();
        Assert.Equal(2, events.Count);
        Assert.Equal(2, events.Select(item => item.Id).Distinct().Count());
    }
    [Fact]
    public async Task ConcurrentCompletionCreatesOnlyOneEvent()
    {
        var graph = await PersonalGraph();
        using var http = AuthenticatedClient(graph.OwnerId);
        var responses = await Task.WhenAll(SetStatus(http, graph.TopicId, "completed"), SetStatus(http, graph.TopicId, "completed"));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        await using var context = Context();
        Assert.Equal(1, await context.Set<OutboxMessage>().CountAsync());
    }
    [Fact]
    public async Task AdminCompletionBelongsToOwnerRatherThanActor()
    {
        var graph = await PersonalGraph();
        var adminId = await AddUser("Admin");
        using var http = AuthenticatedClient(adminId, "Admin");
        Assert.Equal(HttpStatusCode.OK, (await SetStatus(http, graph.TopicId, "completed")).StatusCode);
        await using var context = Context();
        var message = JsonSerializer.Deserialize<TopicCompleted>((await context.Set<OutboxMessage>().SingleAsync()).Payload)!;
        Assert.Equal(graph.OwnerId, message.UserId);
        Assert.NotEqual(adminId, message.UserId);
    }
    [Fact]
    public async Task DeniedInvalidAndParentChangesCreateNoEvents()
    {
        var graph = await PersonalGraph();
        using var anonymous = AuthenticatedClient(null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SetStatus(anonymous, graph.TopicId, "completed")).StatusCode);
        using var other = AuthenticatedClient(await AddUser());
        Assert.Equal(HttpStatusCode.Forbidden, (await SetStatus(other, graph.TopicId, "completed")).StatusCode);
        using var owner = AuthenticatedClient(graph.OwnerId);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetStatus(owner, graph.TopicId, "invalid")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SetStatus(owner, Guid.NewGuid(), "completed")).StatusCode);
        var parent = await PersonalGraph(true);
        using var parentOwner = AuthenticatedClient(parent.OwnerId);
        Assert.Equal(HttpStatusCode.Conflict, (await SetStatus(parentOwner, parent.TopicId, "completed")).StatusCode);
        await using var context = Context();
        Assert.Equal(0, await context.Set<OutboxMessage>().CountAsync());
        Assert.All(await context.Topics.ToListAsync(), topic => Assert.Equal(StudyStatus.NotStarted, topic.StudyStatus));
    }
    [Fact]
    public async Task FailedOutboxInsertRollsBackActualTopicStatus()
    {
        var graph = await PersonalGraph();
        await using (var context = Context())
            await context.Database.ExecuteSqlRawAsync("ALTER TABLE outbox_messages ADD CONSTRAINT test_reject_events CHECK (false)");
        using var http = AuthenticatedClient(graph.OwnerId);
        Assert.Equal(HttpStatusCode.InternalServerError, (await SetStatus(http, graph.TopicId, "completed")).StatusCode);
        await using var check = Context();
        Assert.Equal(StudyStatus.NotStarted, (await check.Topics.SingleAsync()).StudyStatus);
        Assert.Equal(0, await check.Set<OutboxMessage>().CountAsync());
        await using var scope = services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchNextAsync(CancellationToken.None));
    }
    [Fact]
    public async Task PersonalRoadmapCopyHasIndependentCompletionEvent()
    {
        var source = await PersonalGraph();
        await using (var context = Context())
        {
            (await context.Subjects.SingleAsync()).Visibility = SubjectVisibility.Public;
            (await context.Topics.SingleAsync()).StudyStatus = StudyStatus.Completed;
            await context.SaveChangesAsync();
        }
        var learnerId = await AddUser();
        using var learner = AuthenticatedClient(learnerId);
        var response = await learner.PostAsync($"/api/roadmaps/{source.RoadmapId}/copy", null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var copy = (await response.Content.ReadFromJsonAsync<RoadmapCopyResponse>())!;
        Guid copiedTopicId;
        await using (var context = Context())
        {
            var copied = await context.Topics.SingleAsync(topic => topic.RoadmapId == copy.Roadmap.Id);
            copiedTopicId = copied.Id;
            Assert.NotEqual(source.TopicId, copiedTopicId);
            Assert.Equal(StudyStatus.NotStarted, copied.StudyStatus);
        }
        Assert.Equal(HttpStatusCode.OK, (await SetStatus(learner, copiedTopicId, "completed")).StatusCode);
        await using var check = Context();
        Assert.Equal(StudyStatus.Completed, (await check.Topics.SingleAsync(topic => topic.Id == source.TopicId)).StudyStatus);
        var message = JsonSerializer.Deserialize<TopicCompleted>((await check.Set<OutboxMessage>().SingleAsync()).Payload)!;
        Assert.Equal(learnerId, message.UserId);
        Assert.Equal(copiedTopicId, message.TopicId);
        Assert.Equal(copy.Roadmap.Id, message.RoadmapId);
    }
    private sealed class CountingHandler : ITopicCompletedHandler
    {
        private int invocations;
        public int Invocations => Volatile.Read(ref invocations);
        public int FailuresRemaining;
        public bool Block;
        public ITopicCompletedHandler? Inner;
        public int InnerFailures;
        public async Task HandleAsync(TopicCompleted message, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref invocations);
            if (Block) await Task.Delay(Timeout.Infinite, cancellationToken);
            if (Interlocked.Decrement(ref FailuresRemaining) >= 0) throw new IOException("Simulated temporary failure");
            if (Inner is not null)
            {
                try { await Inner.HandleAsync(message, cancellationToken); }
                catch { Interlocked.Increment(ref InnerFailures); throw; }
            }
        }
    }
    private sealed class FailingPublisher : ITopicCompletedPublisher
    {
        public Task PublishAsync(TopicCompleted message, CancellationToken cancellationToken) => throw new IOException("Broker unavailable");
    }
}
