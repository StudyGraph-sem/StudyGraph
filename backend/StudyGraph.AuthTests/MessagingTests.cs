using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;
using StudyGraph.Application.Events;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Messaging;
using StudyGraph.Infrastructure.Persistence;

namespace StudyGraph.AuthTests;

public sealed class MessagingTests : IAsyncLifetime
{
    private readonly string testId = Guid.NewGuid().ToString("N");
    private string connectionString = "";
    private bool schemaCreated;
    private ServiceProvider services = null!;
    private RabbitMqOptions options = null!;
    private RabbitMqClient client = null!;
    private readonly CountingHandler handler = new();
    private TopicCompletedConsumer? consumer;
    private OutboxWorker? outboxWorker;
    private string Schema => "messaging_test_" + testId;

    public async Task InitializeAsync()
    {
        var config = new ConfigurationBuilder().AddUserSecrets<Program>().AddEnvironmentVariables().Build();
        var source = Environment.GetEnvironmentVariable("STUDYGRAPH_TEST_CONNECTION") ?? config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("A test PostgreSQL connection is required.");
        connectionString = new NpgsqlConnectionStringBuilder(source) { SearchPath = Schema }.ConnectionString;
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
        if (!schemaCreated) return;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP SCHEMA {Schema} CASCADE", connection);
        await command.ExecuteNonQueryAsync();
        NpgsqlConnection.ClearPool(connection);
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
    private sealed class CountingHandler : ITopicCompletedHandler
    {
        private int invocations;
        public int Invocations => Volatile.Read(ref invocations);
        public int FailuresRemaining;
        public bool Block;
        public async Task HandleAsync(TopicCompleted message, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref invocations);
            if (Block) await Task.Delay(Timeout.Infinite, cancellationToken);
            if (Interlocked.Decrement(ref FailuresRemaining) >= 0) throw new IOException("Simulated temporary failure");
        }
    }
    private sealed class FailingPublisher : ITopicCompletedPublisher
    {
        public Task PublishAsync(TopicCompleted message, CancellationToken cancellationToken) => throw new IOException("Broker unavailable");
    }
}
