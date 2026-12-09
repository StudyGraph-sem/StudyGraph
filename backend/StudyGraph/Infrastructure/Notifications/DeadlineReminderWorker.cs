using StudyGraph.Application.Services.Interfaces;

namespace StudyGraph.Infrastructure.Notifications;

public sealed class DeadlineReminderWorker(IServiceScopeFactory scopeFactory, ILogger<DeadlineReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var service = scope.ServiceProvider.GetRequiredService<INotificationService>();
                    var count = await service.CreateDueRemindersAsync(stoppingToken);
                    if (count > 0) logger.LogInformation("Created {Count} deadline reminders", count);
                }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning("Deadline reminder scan failed ({ErrorType}); the next scan will retry", error.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
