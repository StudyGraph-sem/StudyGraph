using System.Text.Json;
using System.Text.Json.Serialization;
using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Domain.Entities;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Infrastructure.Persistence;

namespace StudyGraph.AuthTests;

public sealed class ReportingTests : IAsyncLifetime
{
    private readonly string schema = "report_test_" + Guid.NewGuid().ToString("N");
    private readonly string key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    private string connectionString = "";
    private bool schemaCreated;
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;
    private readonly string email = Guid.NewGuid().ToString("N") + "@example.com";
    private readonly FixedClock clock = new();
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    

    public async Task InitializeAsync()
    {
        var config = new ConfigurationBuilder().AddUserSecrets<Program>().AddEnvironmentVariables().Build();
        var connection = Environment.GetEnvironmentVariable("STUDYGRAPH_TEST_CONNECTION")
            ?? config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Set STUDYGRAPH_TEST_CONNECTION or development User Secrets.");
        var builder = new NpgsqlConnectionStringBuilder(connection) { SearchPath = schema };
        connectionString = builder.ConnectionString;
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
            host.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock));
            host.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
            host.UseSetting("Jwt:Key", key);
            host.UseSetting("Jwt:Issuer", "StudyGraph");
            host.UseSetting("Jwt:Audience", "StudyGraph.Client");
        });
        client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        await using (var context = Context())
        {
            context.Users.Add(new User { Id = ownerId, Email = email, DisplayName = "Owner", PasswordHash = "not-used", Role = "User", CreatedAt = clock.UtcNow.UtcDateTime });
            await context.SaveChangesAsync();
        }
        SignIn(ownerId, "User");
        client.DefaultRequestHeaders.Add("Origin", "https://localhost");
        client.DefaultRequestHeaders.Add("X-StudyGraph-CSRF", "1");
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (factory is not null) await factory.DisposeAsync();
        if (!schemaCreated) return;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP SCHEMA IF EXISTS {schema} CASCADE", connection);
        await command.ExecuteNonQueryAsync();
        NpgsqlConnection.ClearPool(connection);
    }

    private AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);
    private void SignIn(Guid id, string role)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = key, ["Jwt:Issuer"] = "StudyGraph", ["Jwt:Audience"] = "StudyGraph.Client"
        }).Build();
        var (token, _) = new JwtTokenService(config).GenerateAccessToken(new User { Id = id, Email = email, Role = role });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }
    private async Task AddTask(string title, DateTimeOffset? dueAt = null, bool completed = false)
    {
        var response = await client.PostAsJsonAsync("/api/tasks", new { title, dueAt });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        if (!completed) return;
        var task = (await response.Content.ReadFromJsonAsync<StudyTaskResponse>(json))!;
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/tasks/{task.Id}/status", new { status = "Completed" })).StatusCode);
    }

    private async Task<Guid> PostIdAsync(string path, object request)
    {
        var response = await client.PostAsJsonAsync(path, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> AddRoadmapAsync(string title, string visibility = "private")
    {
        var subjectId = await PostIdAsync("/api/subjects", new { title = "Предмет " + title, visibility });
        return await PostIdAsync($"/api/subjects/{subjectId}/roadmaps", new { title });
    }

    private async Task AddTopicAsync(Guid roadmapId, decimal weight, bool completed)
    {
        var topicId = await PostIdAsync($"/api/roadmaps/{roadmapId}/topics", new { title = "Учебная тема", importanceWeight = weight });
        if (completed)
            Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/topics/{topicId}/status", new { studyStatus = "completed" })).StatusCode);
    }

    [Fact]
    public async Task RoadmapReportUsesOnlySelectedTopicsAndLabelsAccountTasks()
    {
        var roadmapId = await AddRoadmapAsync("Алгебра");
        await AddTopicAsync(roadmapId, 1, true);
        await AddTopicAsync(roadmapId, 3, false);
        var otherId = await AddRoadmapAsync("Геометрия");
        await AddTopicAsync(otherId, 2, true);
        await AddTask("Общая личная задача", clock.UtcNow.AddDays(1));

        var all = (await client.GetFromJsonAsync<StatisticsResponse>("/api/statistics", json))!;
        Assert.Equal(50m, all.Learning.Percentage);
        var report = (await client.GetFromJsonAsync<ProgressReportResponse>($"/api/reports/progress?roadmapId={roadmapId}", json))!;
        Assert.Equal(roadmapId, report.RoadmapId);
        Assert.Equal("Предмет Алгебра / Алгебра", report.ScopeTitle);
        Assert.Equal(25m, report.Statistics.Learning.Percentage);
        Assert.Equal(2, report.Statistics.Learning.TotalTopics);
        Assert.Equal(1, report.Statistics.Learning.CompletedTopics);
        Assert.Equal(1, report.Statistics.Learning.IncompleteTopics);
        Assert.Equal(roadmapId, Assert.Single(report.Statistics.Learning.Roadmaps!).Id);
        Assert.Equal(25m, Assert.Single(report.Statistics.Learning.Subjects!).Percentage);
        Assert.Equal("Общая личная задача", Assert.Single(report.Tasks).Title);
        Assert.Contains("Задачи пока не привязаны к роадмапам", report.TaskScopeDescription);
        var statistics = (await client.GetFromJsonAsync<StatisticsResponse>($"/api/statistics?roadmapId={roadmapId}", json))!;
        Assert.Equal(report.Statistics.Learning.Percentage, statistics.Learning.Percentage);
        var pdf = await client.GetAsync($"/api/reports/progress/pdf?roadmapId={roadmapId}");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Contains($"studygraph-roadmap-{roadmapId:N}", pdf.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync()));
    }

    [Fact]
    public async Task EmptySelectedRoadmapHasActualZeroProgress()
    {
        var roadmapId = await AddRoadmapAsync("Пустой роадмап");
        var report = (await client.GetFromJsonAsync<ProgressReportResponse>($"/api/reports/progress?roadmapId={roadmapId}", json))!;
        Assert.True(report.Statistics.Learning.IsAvailable);
        Assert.Equal(0m, report.Statistics.Learning.Percentage);
        Assert.Equal(0, report.Statistics.Learning.TotalTopics);
        Assert.Equal(0, report.Statistics.Learning.CompletedTopics);
        Assert.Single(report.Statistics.Learning.Roadmaps!);
    }

    [Theory]
    [InlineData("/api/statistics")]
    [InlineData("/api/reports/progress")]
    [InlineData("/api/reports/progress/pdf")]
    public async Task ForeignAndUnknownRoadmapsAreIndistinguishableEvenForAdmin(string path)
    {
        var roadmapId = await AddRoadmapAsync("Публичный роадмап владельца", "public");
        var otherId = Guid.NewGuid();
        await using (var context = Context())
        {
            context.Users.Add(new User { Id = otherId, Email = "admin-" + email, DisplayName = "Admin", PasswordHash = "unused", Role = "Admin", CreatedAt = clock.UtcNow.UtcDateTime });
            await context.SaveChangesAsync();
        }
        SignIn(otherId, "Admin");
        var foreign = await client.GetAsync($"{path}?roadmapId={roadmapId}&userId={ownerId}");
        var missing = await client.GetAsync($"{path}?roadmapId={Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(missing.StatusCode, foreign.StatusCode);
        Assert.Equal(await missing.Content.ReadAsStringAsync(), await foreign.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{path}?roadmapId=invalid")).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"{path}?roadmapId={roadmapId}")).StatusCode);
    }
    [Fact]
    public async Task StatisticsUseRealTasksAndExposeMissingGraphData()
    {
        await AddTask("Просроченная", clock.UtcNow.AddDays(-1));
        await AddTask("Завершённая", clock.UtcNow.AddDays(-2), true);
        await AddTask("Без срока");
        await AddTask("Ровно дедлайн", clock.UtcNow);
        for (var day = 1; day <= 7; day++) await AddTask($"Будущая {day}", clock.UtcNow.AddDays(day));
        var response = await client.GetAsync("/api/statistics");
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var statistics = (await response.Content.ReadFromJsonAsync<StatisticsResponse>(json))!;
        Assert.Equal(11, statistics.Tasks.TotalTasks);
        Assert.Equal(1, statistics.Tasks.CompletedTasks);
        Assert.Equal(10, statistics.Tasks.IncompleteTasks);
        Assert.Equal(1, statistics.Tasks.OverdueTasks);
        Assert.Equal(5, statistics.Tasks.UpcomingDeadlines.Count);
        Assert.Equal("Ровно дедлайн", statistics.Tasks.UpcomingDeadlines[0].Title);
        Assert.False(statistics.Learning.IsAvailable);
        Assert.Null(statistics.Learning.Percentage);
        Assert.Null(statistics.Learning.TotalTopics);
        Assert.Null(statistics.Learning.Subjects);
        Assert.Null(statistics.Learning.Roadmaps);
        Assert.NotEmpty(statistics.Learning.UnavailableReason!);
    }
    [Fact]
    public async Task ReportAndPdfUseSameUserData()
    {
        await AddTask("Подготовиться к экзамену", clock.UtcNow.AddDays(2));
        var response = await client.GetAsync("/api/reports/progress");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessToken", text, StringComparison.OrdinalIgnoreCase);
        var report = (await response.Content.ReadFromJsonAsync<ProgressReportResponse>(json))!;
        Assert.Equal(ownerId, report.User.Id);
        Assert.Null(report.ScopeTitle);
        Assert.Equal("Подготовиться к экзамену", Assert.Single(report.Tasks).Title);
        Assert.Equal(clock.UtcNow.UtcDateTime, report.Statistics.GeneratedAt);
        var pdf = await client.GetAsync("/api/reports/progress/pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.Contains("studygraph-report-", pdf.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal("no-store", pdf.Headers.CacheControl?.ToString());
        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }
    [Fact]
    public async Task EmptyReportIsValidAndDoesNotInventLearningProgress()
    {
        var report = (await client.GetFromJsonAsync<ProgressReportResponse>("/api/reports/progress", json))!;
        Assert.Empty(report.Tasks);
        Assert.Equal(0, report.Statistics.Tasks.TotalTasks);
        Assert.Empty(report.Statistics.Tasks.UpcomingDeadlines);
        Assert.Null(report.Statistics.Learning.CompletedTopics);
        Assert.Null(report.Statistics.Learning.Percentage);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/reports/progress/pdf")).StatusCode);
    }
    [Fact]
    public async Task AnotherUserCannotReadOwnerTasksEvenWithQueryParameter()
    {
        await AddTask("Секретная задача владельца");
        var otherId = Guid.NewGuid();
        await using (var context = Context())
        {
            context.Users.Add(new User { Id = otherId, Email = "other-" + email, DisplayName = "Other", PasswordHash = "unused", Role = "Admin", CreatedAt = clock.UtcNow.UtcDateTime });
            await context.SaveChangesAsync();
        }
        SignIn(otherId, "Admin");
        var report = (await client.GetFromJsonAsync<ProgressReportResponse>($"/api/reports/progress?userId={ownerId}", json))!;
        Assert.Equal(otherId, report.User.Id);
        Assert.Empty(report.Tasks);
        var statistics = (await client.GetFromJsonAsync<StatisticsResponse>($"/api/statistics?userId={ownerId}", json))!;
        Assert.Equal(0, statistics.Tasks.TotalTasks);
    }
    [Theory]
    [InlineData("/api/statistics")]
    [InlineData("/api/reports/progress")]
    [InlineData("/api/reports/progress/pdf")]
    public async Task RequiresExistingAuthenticatedUser(string path)
    {
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
        SignIn(Guid.NewGuid(), "User");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
        SignIn(Guid.Empty, "User");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
    }
    private sealed class FixedClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
