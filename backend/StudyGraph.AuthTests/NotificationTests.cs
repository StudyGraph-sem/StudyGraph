using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Persistence;
using StudyGraph.Infrastructure.Notifications;
using Microsoft.Extensions.Logging.Abstractions;

namespace StudyGraph.AuthTests;

public sealed class NotificationTests : IAsyncLifetime
{
    private readonly string schema = "notification_test_" + Guid.NewGuid().ToString("N");
    private readonly string key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly FixedClock clock = new();
    private string connectionString = "";
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;
    private bool schemaCreated;

    public async Task InitializeAsync()
    {
        var config = new ConfigurationBuilder().AddUserSecrets<Program>().AddEnvironmentVariables().Build();
        var connection = Environment.GetEnvironmentVariable("STUDYGRAPH_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set STUDYGRAPH_TEST_CONNECTION to a separate test database.");
        connectionString = new NpgsqlConnectionStringBuilder(connection) { SearchPath = schema }.ConnectionString;
        await using (var database = new NpgsqlConnection(connectionString))
        {
            await database.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE SCHEMA {schema}", database);
            await command.ExecuteNonQueryAsync();
            schemaCreated = true;
        }
        await using (var context = Context()) await context.Database.MigrateAsync();
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Development");
            host.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
            host.UseSetting("Jwt:Key", key);
            host.UseSetting("Notifications:WorkerEnabled", "false");
            host.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock));
        });
        client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await using (var context = Context())
        {
            context.Users.Add(NewUser(ownerId));
            await context.SaveChangesAsync();
        }
        SignIn(ownerId);
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (factory is not null) await factory.DisposeAsync();
        if (!schemaCreated) return;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", connection);
        await command.ExecuteNonQueryAsync();
        NpgsqlConnection.ClearPool(connection);
    }

    private AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);
    private User NewUser(Guid id) => new() { Id = id, Email = id + "@example.com", DisplayName = "Test", Role = "User", PasswordHash = "unused", CreatedAt = clock.Now.UtcDateTime };
    private void SignIn(Guid id)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = key, ["Jwt:Issuer"] = "StudyGraph", ["Jwt:Audience"] = "StudyGraph.Client"
        }).Build();
        var (token, _) = new JwtTokenService(config).GenerateAccessToken(NewUser(id));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }
    private async Task<Guid> AddTask(DateTime? dueAt, StudyTaskStatus status = StudyTaskStatus.Todo)
    {
        await using var context = Context();
        var task = new StudyTask { Id = Guid.NewGuid(), UserId = ownerId, Title = "Подготовить доклад", DueAt = dueAt,
            Status = status, CreatedAt = clock.Now.UtcDateTime, UpdatedAt = clock.Now.UtcDateTime };
        context.StudyTasks.Add(task);
        await context.SaveChangesAsync();
        return task.Id;
    }
    private async Task<int> Generate()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<INotificationService>().CreateDueRemindersAsync(CancellationToken.None);
    }
    private async Task<NotificationPageResponse> List() => (await client.GetFromJsonAsync<NotificationPageResponse>("/api/notifications"))!;

    [Fact]
    public async Task CreatesOnlyUpcomingRemindersWithinTwentyFourHoursAndDoesNotDuplicate()
    {
        await AddTask(clock.Now.AddHours(24).UtcDateTime);
        await AddTask(clock.Now.AddHours(25).UtcDateTime);
        await AddTask(clock.Now.UtcDateTime);
        await AddTask(clock.Now.AddHours(-1).UtcDateTime);
        await AddTask(null);
        await AddTask(clock.Now.AddHours(1).UtcDateTime, StudyTaskStatus.Completed);
        Assert.Equal(1, await Generate());
        Assert.Equal(0, await Generate());
        var page = await List();
        Assert.Single(page.Items);
        Assert.Equal(1, page.UnreadCount);
        Assert.Equal(24, (await client.GetFromJsonAsync<NotificationSettingsResponse>("/api/notifications/settings"))!.ReminderHoursBeforeDeadline);
    }

    [Fact]
    public async Task DisabledSettingsPersistAndPreventNewReminders()
    {
        await AddTask(clock.Now.AddHours(1).UtcDateTime);
        Assert.True((await client.GetFromJsonAsync<NotificationSettingsResponse>("/api/notifications/settings"))!.DeadlineRemindersEnabled);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/notifications/settings", new { deadlineRemindersEnabled = false })).StatusCode);
        Assert.False((await client.GetFromJsonAsync<NotificationSettingsResponse>("/api/notifications/settings"))!.DeadlineRemindersEnabled);
        Assert.Equal(0, await Generate());
        await client.PutAsJsonAsync("/api/notifications/settings", new { deadlineRemindersEnabled = true });
        Assert.Equal(1, await Generate());
    }

    [Fact]
    public async Task ReadIsIdempotentAndDoesNotExposeOtherUsersNotifications()
    {
        await AddTask(clock.Now.AddHours(1).UtcDateTime);
        await Generate();
        var notification = Assert.Single((await List()).Items);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsync($"/api/notifications/{notification.Id}/read", null)).StatusCode);
        var readAt = Assert.Single((await List()).Items).ReadAt;
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsync($"/api/notifications/{notification.Id}/read", null)).StatusCode);
        Assert.Equal(readAt, Assert.Single((await List()).Items).ReadAt);
        Assert.Equal(0, (await client.GetFromJsonAsync<UnreadNotificationCountResponse>("/api/notifications/unread-count"))!.UnreadCount);
        var otherId = Guid.NewGuid();
        await using (var context = Context()) { context.Users.Add(NewUser(otherId)); await context.SaveChangesAsync(); }
        SignIn(otherId);
        Assert.Empty((await List()).Items);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsync($"/api/notifications/{notification.Id}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsync($"/api/notifications/{Guid.NewGuid()}/read", null)).StatusCode);
    }

    [Fact]
    public async Task ReschedulingCompletingAndDeletingDoNotLeaveStaleReminders()
    {
        var id = await AddTask(clock.Now.AddHours(1).UtcDateTime);
        await Generate();
        await using (var context = Context())
        {
            await context.StudyTasks.Where(task => task.Id == id).ExecuteUpdateAsync(update => update.SetProperty(task => task.DueAt, clock.Now.AddHours(2).UtcDateTime));
        }
        Assert.Empty((await List()).Items);
        Assert.Equal(1, await Generate());
        Assert.Single((await List()).Items);
        await using (var context = Context())
        {
            await context.StudyTasks.Where(task => task.Id == id).ExecuteUpdateAsync(update => update.SetProperty(task => task.Status, StudyTaskStatus.Completed));
        }
        Assert.Empty((await List()).Items);
        await using (var context = Context())
        {
            await context.StudyTasks.Where(task => task.Id == id).ExecuteDeleteAsync();
            Assert.Empty(await context.Set<DeadlineNotification>().ToListAsync());
        }
    }

    [Fact]
    public async Task ConcurrentScansAndDatabaseConstraintPreventDuplicates()
    {
        await AddTask(clock.Now.AddHours(2).UtcDateTime);
        var results = await Task.WhenAll(Generate(), Generate());
        Assert.Equal(1, results.Sum());
        var notification = Assert.Single((await List()).Items);
        await using var context = Context();
        context.Set<DeadlineNotification>().Add(new() { Id = Guid.NewGuid(), UserId = ownerId, TaskId = notification.TaskId,
            DueAt = notification.DueAt, CreatedAt = clock.Now.UtcDateTime });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }

    [Fact]
    public async Task PaginationIsBoundedAndDeterministic()
    {
        await AddTask(clock.Now.AddHours(1).UtcDateTime);
        await AddTask(clock.Now.AddHours(2).UtcDateTime);
        await Generate();
        var first = (await client.GetFromJsonAsync<NotificationPageResponse>("/api/notifications?page=1&pageSize=1"))!;
        var second = (await client.GetFromJsonAsync<NotificationPageResponse>("/api/notifications?page=2&pageSize=1"))!;
        Assert.Equal(2, first.TotalCount);
        Assert.NotEqual(Assert.Single(first.Items).Id, Assert.Single(second.Items).Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/notifications?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/notifications?pageSize=101")).StatusCode);
    }

    [Theory]
    [InlineData("/api/notifications")]
    [InlineData("/api/notifications/settings")]
    [InlineData("/api/notifications/unread-count")]
    public async Task RequiresExistingAuthenticatedUser(string path)
    {
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
        SignIn(Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
    }

    private sealed class FixedClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task WorkerStopsWithoutWaitingForNextScan()
    {
        using var worker = new DeadlineReminderWorker(factory.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<DeadlineReminderWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await worker.StopAsync(timeout.Token);
        Assert.True(worker.ExecuteTask!.IsCompleted);
    }
}
