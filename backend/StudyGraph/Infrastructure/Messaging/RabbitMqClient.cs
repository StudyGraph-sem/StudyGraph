using System.Text.Json;
using RabbitMQ.Client;
using StudyGraph.Application.Events;
using StudyGraph.Application.Services.Interfaces;
namespace StudyGraph.Infrastructure.Messaging;

public sealed class RabbitMqClient(RabbitMqOptions options) : ITopicCompletedPublisher, IAsyncDisposable
{
    private readonly SemaphoreSlim connectionLock = new(1, 1);
    private IConnection? connection;
    private int disposed;
    public async Task<IChannel> OpenChannelAsync(CancellationToken cancellationToken)
    {
        await connectionLock.WaitAsync(cancellationToken);
        try
        {
            if (connection is null || !connection.IsOpen)
            {
                if (connection is not null) await connection.DisposeAsync();
                var factory = new ConnectionFactory {
                    HostName = options.HostName, Port = options.Port, UserName = options.UserName,
                    Password = options.Password, VirtualHost = options.VirtualHost,
                    AutomaticRecoveryEnabled = false, RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
                    ContinuationTimeout = TimeSpan.FromSeconds(10)
                };
                connection = await factory.CreateConnectionAsync(cancellationToken);
            }
            var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), cancellationToken);
            try
            {
                await channel.ExchangeDeclareAsync(options.Exchange, ExchangeType.Direct, true, cancellationToken: cancellationToken);
                await channel.ExchangeDeclareAsync(options.DeadExchange, ExchangeType.Direct, true, cancellationToken: cancellationToken);
                await channel.QueueDeclareAsync(options.DeadQueue, true, false, false,
                    new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: cancellationToken);
                await channel.QueueBindAsync(options.DeadQueue, options.DeadExchange, TopicCompleted.EventType, cancellationToken: cancellationToken);
                await channel.QueueDeclareAsync(options.Queue, true, false, false, new Dictionary<string, object?> {
                    ["x-queue-type"] = "quorum", ["x-delivery-limit"] = 5,
                    ["x-dead-letter-exchange"] = options.DeadExchange,
                    ["x-dead-letter-routing-key"] = TopicCompleted.EventType,
                    ["x-dead-letter-strategy"] = "at-least-once", ["x-overflow"] = "reject-publish"
                }, cancellationToken: cancellationToken);
                await channel.QueueBindAsync(options.Queue, options.Exchange, TopicCompleted.EventType, cancellationToken: cancellationToken);
                return channel;
            }
            catch { await channel.DisposeAsync(); throw; }
        }
        finally { connectionLock.Release(); }
    }
    public async Task PublishAsync(TopicCompleted message, CancellationToken cancellationToken)
    {
        message.Validate();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        cancellationToken = timeout.Token;
        await using var channel = await OpenChannelAsync(cancellationToken);
        await channel.BasicPublishAsync(options.Exchange, TopicCompleted.EventType, true,
            Properties(message.EventId.ToString()), JsonSerializer.SerializeToUtf8Bytes(message), cancellationToken);
    }
    public async Task PublishDeadLetterAsync(byte[] body, string? messageId, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        cancellationToken = timeout.Token;
        await using var channel = await OpenChannelAsync(cancellationToken);
        await channel.BasicPublishAsync(options.DeadExchange, TopicCompleted.EventType, true, Properties(messageId), body, cancellationToken);
    }
    private static BasicProperties Properties(string? id) => new() {
        Persistent = true, ContentType = "application/json", Type = TopicCompleted.EventType, MessageId = id
    };
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        if (connection is not null) await connection.DisposeAsync();
        connectionLock.Dispose();
    }
}
