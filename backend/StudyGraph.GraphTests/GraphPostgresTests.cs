using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using StudyGraph.Application.Graph.DTOs.Requests;
using StudyGraph.Application.Graph.DTOs.Responses;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Persistence;

namespace StudyGraph.GraphTests;

public sealed class PostgreSqlFactAttribute : FactAttribute
{
    public PostgreSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("STUDYGRAPH_TEST_CONNECTION")))
            Skip = "Set STUDYGRAPH_TEST_CONNECTION to the dedicated studygraph_tests database.";
    }
}

public sealed class GraphPostgresTests : IAsyncLifetime
{
    private readonly string schema = "graph_test_" + Guid.NewGuid().ToString("N");
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly string jwtKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    private string connectionString = "";
    private bool schemaCreated;
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient owner = null!;
    private HttpClient guest = null!;

    public async Task InitializeAsync()
    {
        var connection = Environment.GetEnvironmentVariable("STUDYGRAPH_TEST_CONNECTION")!;
        var builder = new NpgsqlConnectionStringBuilder(connection);
        if (builder.Database != "studygraph_tests")
            throw new InvalidOperationException("Integration tests require the dedicated studygraph_tests database.");
        builder.SearchPath = schema;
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
            host.ConfigureLogging(logging => logging.ClearProviders());
            host.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
            host.UseSetting("Jwt:Key", jwtKey);
            host.UseSetting("Jwt:Issuer", "StudyGraph");
            host.UseSetting("Jwt:Audience", "StudyGraph.Client");
        });
        owner = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        guest = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var user = new User { Id = ownerId, Email = $"{ownerId}@example.com", DisplayName = "Owner", PasswordHash = "not-used", Role = "User", CreatedAt = DateTime.UtcNow };
        await using (var context = Context()) { context.Users.Add(user); await context.SaveChangesAsync(); }
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = jwtKey, ["Jwt:Issuer"] = "StudyGraph", ["Jwt:Audience"] = "StudyGraph.Client"
        }).Build();
        var (token, _) = new JwtTokenService(config).GenerateAccessToken(user);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public async Task DisposeAsync()
    {
        owner?.Dispose();
        guest?.Dispose();
        if (factory is not null) await factory.DisposeAsync();
        if (!schemaCreated) return;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP SCHEMA IF EXISTS {schema} CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }

    private AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);

    [PostgreSqlFact]
    public async Task TopicWithNoteCannotBeDeleted()
    {
        var subject = (await (await owner.PostAsJsonAsync("/api/subjects", new SubjectInput("Subject", "private"))).Content.ReadFromJsonAsync<SubjectResponse>())!;
        var roadmap = (await (await owner.PostAsJsonAsync($"/api/subjects/{subject.Id}/roadmaps", new RoadmapInput("Roadmap"))).Content.ReadFromJsonAsync<RoadmapResponse>())!;
        var topic = (await (await owner.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/topics", new TopicInput("Topic", 1))).Content.ReadFromJsonAsync<TopicResponse>())!;
        var note = new Note { Id = Guid.NewGuid(), TopicId = topic.Id, Title = "Note", Content = "Text", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        await using (var context = Context()) { context.Notes.Add(note); await context.SaveChangesAsync(); }
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync($"/api/topics/{topic.Id}")).StatusCode);
        await using (var context = Context())
        {
            Assert.True(await context.Topics.AnyAsync(item => item.Id == topic.Id));
            Assert.True(await context.Notes.AnyAsync(item => item.Id == note.Id));
            context.Notes.Remove(note);
            await context.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/topics/{topic.Id}")).StatusCode);
    }

    [PostgreSqlFact]
    public async Task ApiPersistsGraphAndChecksHierarchyAccessAndCompletion()
    {
        var subjectResponse = await owner.PostAsJsonAsync("/api/subjects", new SubjectInput("Backend", "private"));
        Assert.Equal(HttpStatusCode.Created, subjectResponse.StatusCode);
        var subject = (await subjectResponse.Content.ReadFromJsonAsync<SubjectResponse>())!;
        var roadmapResponse = await owner.PostAsJsonAsync($"/api/subjects/{subject.Id}/roadmaps", new RoadmapInput("Roadmap"));
        Assert.Equal(HttpStatusCode.Created, roadmapResponse.StatusCode);
        var roadmap = (await roadmapResponse.Content.ReadFromJsonAsync<RoadmapResponse>())!;
        var path = $"/api/roadmaps/{roadmap.Id}";
        var parentResponse = await owner.PostAsJsonAsync($"{path}/topics", new TopicInput("Parent", 1, PositionX: 12.5m, PositionY: -4, Level: 1));
        var childResponse = await owner.PostAsJsonAsync($"{path}/topics", new TopicInput("Child", 1, Level: 2));
        Assert.Equal(HttpStatusCode.Created, parentResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, childResponse.StatusCode);
        var parent = (await parentResponse.Content.ReadFromJsonAsync<TopicResponse>())!;
        var child = (await childResponse.Content.ReadFromJsonAsync<TopicResponse>())!;
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync($"{path}/dependencies", new TopicLinkInput(parent.Id, child.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"{path}/dependencies", new TopicLinkInput(child.Id, parent.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"{path}/graph")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PatchAsJsonAsync($"/api/topics/{parent.Id}/status", new TopicStatusInput("completed"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PatchAsJsonAsync($"/api/topics/{child.Id}/status", new TopicStatusInput("completed"))).StatusCode);
        var graph = (await owner.GetFromJsonAsync<RoadmapGraphResponse>($"{path}/graph"))!;
        Assert.True(graph.IsCompleted);
        Assert.Equal(2, graph.Topics.Count);
        var savedParent = Assert.Single(graph.Topics, topic => topic.Id == parent.Id);
        Assert.True(savedParent.IsCompleted);
        Assert.Equal(1, savedParent.Level);
        Assert.Equal(12.5m, savedParent.PositionX);
        Assert.Equal(-4, savedParent.PositionY);
        var savedLink = Assert.Single(graph.Links);
        Assert.Equal(parent.Id, savedLink.ParentTopicId);
        Assert.Equal(child.Id, savedLink.ChildTopicId);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync($"/api/subjects/{subject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PatchAsJsonAsync($"/api/topics/{child.Id}/status", new TopicStatusInput("not_started"))).StatusCode);
        Assert.False((await owner.GetFromJsonAsync<RoadmapGraphResponse>($"{path}/graph"))!.IsCompleted);
    }
}
