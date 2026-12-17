using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using StudyGraph.Application.Events;
using StudyGraph.Application.Services.Interfaces;
namespace StudyGraph.Infrastructure.Messaging;

public sealed class TopicCompletedConsumer(RabbitMqClient client, RabbitMqOptions options, IServiceScopeFactory scopes,
    ILogger<TopicCompletedConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ConsumeAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception error) { logger.LogWarning("Consumer disconnected ({ErrorType})", error.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        await using var channel = await client.OpenChannelAsync(stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, _) => { disconnected.TrySetResult(); return Task.CompletedTask; };
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            var body = delivery.Body.ToArray();
            try
            {
                TopicCompleted? message = null;
                try
                {
                    if (body.Length > 16384 || delivery.BasicProperties.Type != TopicCompleted.EventType)
                        throw new InvalidDataException("Unsupported message envelope.");
                    message = JsonSerializer.Deserialize<TopicCompleted>(body) ?? throw new InvalidDataException("Empty message.");
                    message.Validate();
                    if (delivery.BasicProperties.MessageId != message.EventId.ToString()) throw new InvalidDataException("Message identifier mismatch.");
                }
                catch (Exception error) when (error is JsonException or ArgumentException or InvalidDataException)
                {
                    await client.PublishDeadLetterAsync(body, delivery.BasicProperties.MessageId, stoppingToken);
                    await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
                    logger.LogWarning("Invalid TopicCompleted message moved to dead queue");
                    return;
                }
                for (var attempt = 1; attempt <= options.ConsumerAttempts; attempt++)
                {
                    try
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        await scope.ServiceProvider.GetRequiredService<ITopicCompletedProcessor>().ProcessAsync(message, stoppingToken);
                        break;
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                    catch (Exception error)
                    {
                        logger.LogWarning("TopicCompleted {EventId} attempt {Attempt} failed ({ErrorType})", message.EventId, attempt, error.GetType().Name);
                        if (attempt == options.ConsumerAttempts || error is InvalidDataException)
                        {
                            await client.PublishDeadLetterAsync(body, message.EventId.ToString(), stoppingToken);
                            await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
                            return;
                        }
                        await Task.Delay(options.RetryDelayMilliseconds * attempt, stoppingToken);
                    }
                }
                await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception error)
            {
                logger.LogWarning("Delivery left unacknowledged ({ErrorType})", error.GetType().Name);
                disconnected.TrySetResult();
            }
        };
        var tag = await channel.BasicConsumeAsync(options.Queue, false, consumer, stoppingToken);
        try { await disconnected.Task.WaitAsync(stoppingToken); }
        finally
        {
            if (channel.IsOpen)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await channel.BasicCancelAsync(tag, false, timeout.Token);
            }
        }
    }
}
