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
        builder.Database = "studygraph_graph_tests";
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

    private async Task<HttpClient> CreateStudentAsync()
    {
        var student = new User { Id = Guid.NewGuid(), Email = $"{Guid.NewGuid()}@example.com", DisplayName = "Student", PasswordHash = "not-used", Role = "User", CreatedAt = DateTime.UtcNow };
        await using (var context = Context()) { context.Users.Add(student); await context.SaveChangesAsync(); }
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = jwtKey, ["Jwt:Issuer"] = "StudyGraph", ["Jwt:Audience"] = "StudyGraph.Client"
        }).Build();
        var (token, _) = new JwtTokenService(config).GenerateAccessToken(student);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [PostgreSqlFact]
    public async Task OwnerCanUpdateAndDeleteGraphObjectsInOrder()
    {
        var createdSubject = await owner.PostAsJsonAsync("/api/subjects", new SubjectInput("Subject", "private"));
        Assert.Equal(HttpStatusCode.Created, createdSubject.StatusCode);
        var subject = (await createdSubject.Content.ReadFromJsonAsync<SubjectResponse>())!;
        var updatedSubject = await owner.PutAsJsonAsync($"/api/subjects/{subject.Id}", new SubjectInput("Updated subject", "private", "Details"));
        Assert.Equal(HttpStatusCode.OK, updatedSubject.StatusCode);
        var storedSubject = (await owner.GetFromJsonAsync<SubjectResponse>($"/api/subjects/{subject.Id}"))!;
        Assert.Equal("Updated subject", storedSubject.Title);
        Assert.Equal("Details", storedSubject.Description);

        var createdRoadmap = await owner.PostAsJsonAsync($"/api/subjects/{subject.Id}/roadmaps", new RoadmapInput("Roadmap"));
        Assert.Equal(HttpStatusCode.Created, createdRoadmap.StatusCode);
        var roadmap = (await createdRoadmap.Content.ReadFromJsonAsync<RoadmapResponse>())!;
        var updatedRoadmap = await owner.PutAsJsonAsync($"/api/roadmaps/{roadmap.Id}", new RoadmapInput("Updated roadmap", "Details"));
        Assert.Equal(HttpStatusCode.OK, updatedRoadmap.StatusCode);
        Assert.Equal("Updated roadmap", (await owner.GetFromJsonAsync<RoadmapResponse>($"/api/roadmaps/{roadmap.Id}"))!.Title);

        var path = $"/api/roadmaps/{roadmap.Id}";
        var createdParent = await owner.PostAsJsonAsync($"{path}/topics", new TopicInput("Parent", 1));
        var createdChild = await owner.PostAsJsonAsync($"{path}/topics", new TopicInput("Child", 1));
        Assert.Equal(HttpStatusCode.Created, createdParent.StatusCode);
        Assert.Equal(HttpStatusCode.Created, createdChild.StatusCode);
        var parent = (await createdParent.Content.ReadFromJsonAsync<TopicResponse>())!;
        var child = (await createdChild.Content.ReadFromJsonAsync<TopicResponse>())!;
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync($"/api/topics/{child.Id}", new TopicInput("Updated child", 2, PositionX: 15.5m, PositionY: -9, Level: 4))).StatusCode);
        var storedChild = (await owner.GetFromJsonAsync<TopicResponse>($"/api/topics/{child.Id}"))!;
        Assert.Equal("Updated child", storedChild.Title);
        Assert.Equal(4, storedChild.Level);
        Assert.Equal(15.5m, storedChild.PositionX);
        Assert.Equal(-9, storedChild.PositionY);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync($"{path}/dependencies", new TopicLinkInput(parent.Id, child.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync($"/api/subjects/{subject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"{path}/dependencies/{parent.Id}/{child.Id}")).StatusCode);
        Assert.Empty((await owner.GetFromJsonAsync<TopicLinkResponse[]>($"{path}/dependencies"))!);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/topics/{child.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/topics/{child.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/topics/{parent.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/subjects/{subject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/subjects/{subject.Id}")).StatusCode);
    }

    [PostgreSqlFact]
    public async Task SharedReadDoesNotGrantWriteAndOldLinkStopsWorking()
    {
        using var student = await CreateStudentAsync();
        var response = await owner.PostAsJsonAsync("/api/subjects", new SubjectInput("Shared", "unlisted"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var subject = (await response.Content.ReadFromJsonAsync<SubjectResponse>())!;
        var createdRoadmap = await owner.PostAsJsonAsync($"/api/subjects/{subject.Id}/roadmaps", new RoadmapInput("Roadmap"));
        var roadmap = (await createdRoadmap.Content.ReadFromJsonAsync<RoadmapResponse>())!;
        var createdTopic = await owner.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/topics", new TopicInput("Topic", 1));
        var topic = (await createdTopic.Content.ReadFromJsonAsync<TopicResponse>())!;
        var path = $"/api/subjects/{subject.Id}";
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(path)).StatusCode);
        var link = (await owner.GetFromJsonAsync<ShareLinkResponse>($"{path}/share-link"))!;
        var token = new Uri(link.ShareUrl).Fragment["#shareToken=".Length..];
        student.DefaultRequestHeaders.Add("X-StudyGraph-Share-Token", token);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync($"{path}/roadmaps")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync($"/api/roadmaps/{roadmap.Id}/graph")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PutAsJsonAsync($"/api/topics/{topic.Id}", new TopicInput("Changed", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.DeleteAsync($"/api/topics/{topic.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PutAsJsonAsync(path, new SubjectInput("Changed", "public"))).StatusCode);
        Assert.Equal("Topic", (await owner.GetFromJsonAsync<TopicResponse>($"/api/topics/{topic.Id}"))!.Title);
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync(path, new SubjectInput("Shared", "private"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync($"/api/roadmaps/{roadmap.Id}/graph")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync(path, new SubjectInput("Shared", "unlisted"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(path)).StatusCode);
        var newLink = (await owner.GetFromJsonAsync<ShareLinkResponse>($"{path}/share-link"))!;
        var newToken = new Uri(newLink.ShareUrl).Fragment["#shareToken=".Length..];
        Assert.NotEqual(token, newToken);
        student.DefaultRequestHeaders.Remove("X-StudyGraph-Share-Token");
        student.DefaultRequestHeaders.Add("X-StudyGraph-Share-Token", newToken);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync(path)).StatusCode);
    }

    [PostgreSqlFact]
    public async Task DatabaseRejectsOrphanNotesAndDirectTopicDeletion()
    {
        var subject = (await (await owner.PostAsJsonAsync("/api/subjects", new SubjectInput("Subject", "private"))).Content.ReadFromJsonAsync<SubjectResponse>())!;
        var roadmap = (await (await owner.PostAsJsonAsync($"/api/subjects/{subject.Id}/roadmaps", new RoadmapInput("Roadmap"))).Content.ReadFromJsonAsync<RoadmapResponse>())!;
        var topic = (await (await owner.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/topics", new TopicInput("Topic", 1))).Content.ReadFromJsonAsync<TopicResponse>())!;
        var note = new Note { Id = Guid.NewGuid(), TopicId = topic.Id, Title = "Note", Content = "Text", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        await using (var context = Context()) { context.Notes.Add(note); await context.SaveChangesAsync(); }
        await using (var context = Context())
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => context.Topics.Where(item => item.Id == topic.Id).ExecuteDeleteAsync());
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        }
        await using (var context = Context())
        {
            Assert.True(await context.Topics.AnyAsync(item => item.Id == topic.Id));
            Assert.True(await context.Notes.AnyAsync(item => item.Id == note.Id));
            context.Notes.Add(new Note { Id = Guid.NewGuid(), TopicId = Guid.NewGuid(), Title = "Invalid", Content = "Text", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        }
    }

    [PostgreSqlFact]
    public async Task CopyCreatesPrivateIndependentGraphAndResetsProgress()
    {
        var otherUser = new User { Id = Guid.NewGuid(), Email = $"{Guid.NewGuid()}@example.com", DisplayName = "Student", PasswordHash = "not-used", Role = "User", CreatedAt = DateTime.UtcNow };
        await using (var context = Context()) { context.Users.Add(otherUser); await context.SaveChangesAsync(); }
        using var student = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = jwtKey, ["Jwt:Issuer"] = "StudyGraph", ["Jwt:Audience"] = "StudyGraph.Client" }).Build();
        var (token, _) = new JwtTokenService(config).GenerateAccessToken(otherUser);
        student.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var subject = (await (await owner.PostAsJsonAsync("/api/subjects", new SubjectInput("Subject", "public", "Details"))).Content.ReadFromJsonAsync<SubjectResponse>())!;
        var roadmap = (await (await owner.PostAsJsonAsync($"/api/subjects/{subject.Id}/roadmaps", new RoadmapInput("Roadmap"))).Content.ReadFromJsonAsync<RoadmapResponse>())!;
        var path = $"/api/roadmaps/{roadmap.Id}";
        var parent = (await (await owner.PostAsJsonAsync($"{path}/topics", new TopicInput("Parent", 1, PositionX: 5, Level: 1))).Content.ReadFromJsonAsync<TopicResponse>())!;
        var child = (await (await owner.PostAsJsonAsync($"{path}/topics", new TopicInput("Child", 2, Level: 2))).Content.ReadFromJsonAsync<TopicResponse>())!;
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync($"{path}/dependencies", new TopicLinkInput(parent.Id, child.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PatchAsJsonAsync($"/api/topics/{child.Id}/status", new TopicStatusInput("completed"))).StatusCode);
        await using (var context = Context())
        {
            context.Notes.Add(new Note { Id = Guid.NewGuid(), TopicId = child.Id, Title = "Private", Content = "Private note", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await context.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsync($"{path}/copy", null)).StatusCode);
        var result = await student.PostAsync($"{path}/copy", null);
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var copy = (await result.Content.ReadFromJsonAsync<RoadmapCopyResponse>())!;
        Assert.NotEqual(subject.Id, copy.Subject.Id);
        Assert.NotEqual(roadmap.Id, copy.Roadmap.Id);
        Assert.Equal("private", copy.Subject.Visibility);
        Assert.Equal("Subject", copy.Subject.Title);
        Assert.Equal("Details", copy.Subject.Description);
        Assert.Equal(copy.Subject.Id, copy.Roadmap.SubjectId);
        var graph = (await student.GetFromJsonAsync<RoadmapGraphResponse>($"/api/roadmaps/{copy.Roadmap.Id}/graph"))!;
        Assert.False(graph.IsCompleted);
        Assert.Equal(2, graph.Topics.Count);
        Assert.All(graph.Topics, item => { Assert.False(item.IsCompleted); Assert.Equal("not_started", item.StudyStatus); });
        var copiedParent = Assert.Single(graph.Topics, item => item.Title == "Parent");
        var copiedChild = Assert.Single(graph.Topics, item => item.Title == "Child");
        Assert.NotEqual(parent.Id, copiedParent.Id);
        Assert.NotEqual(child.Id, copiedChild.Id);
        Assert.Equal(1, copiedParent.Level);
        Assert.Equal(5, copiedParent.PositionX);
        var link = Assert.Single(graph.Links);
        Assert.Equal(copiedParent.Id, link.ParentTopicId);
        Assert.Equal(copiedChild.Id, link.ChildTopicId);
        await using (var context = Context())
        {
            Assert.Equal(otherUser.Id, (await context.Subjects.SingleAsync(item => item.Id == copy.Subject.Id)).OwnerUserId);
            Assert.False(await context.Notes.AnyAsync(note => note.TopicId == copiedChild.Id));
        }
        Assert.Equal(HttpStatusCode.OK, (await student.PutAsJsonAsync($"/api/topics/{copiedChild.Id}", new TopicInput("Changed", 1))).StatusCode);
        Assert.Equal("Child", (await owner.GetFromJsonAsync<TopicResponse>($"/api/topics/{child.Id}"))!.Title);
        Assert.True((await owner.GetFromJsonAsync<RoadmapGraphResponse>($"{path}/graph"))!.IsCompleted);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync($"/api/roadmaps/{copy.Roadmap.Id}/graph")).StatusCode);
    }

    [PostgreSqlFact]
    public async Task CopyRequiresReadAccessIncludingShareToken()
    {
        var subject = (await (await owner.PostAsJsonAsync("/api/subjects", new SubjectInput("Subject", "unlisted"))).Content.ReadFromJsonAsync<SubjectResponse>())!;
        var roadmap = (await (await owner.PostAsJsonAsync($"/api/subjects/{subject.Id}/roadmaps", new RoadmapInput("Roadmap"))).Content.ReadFromJsonAsync<RoadmapResponse>())!;
        var otherUser = new User { Id = Guid.NewGuid(), Email = $"{Guid.NewGuid()}@example.com", DisplayName = "Student", PasswordHash = "not-used", Role = "User", CreatedAt = DateTime.UtcNow };
        await using (var context = Context()) { context.Users.Add(otherUser); await context.SaveChangesAsync(); }
        using var student = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = jwtKey, ["Jwt:Issuer"] = "StudyGraph", ["Jwt:Audience"] = "StudyGraph.Client" }).Build();
        var (token, _) = new JwtTokenService(config).GenerateAccessToken(otherUser);
        student.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var path = $"/api/roadmaps/{roadmap.Id}/copy";
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsync(path, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.PostAsync($"/api/roadmaps/{Guid.NewGuid()}/copy", null)).StatusCode);
        using var invalid = new HttpRequestMessage(HttpMethod.Post, path);
        invalid.Headers.Add("X-StudyGraph-Share-Token", "invalid");
        Assert.Equal(HttpStatusCode.BadRequest, (await student.SendAsync(invalid)).StatusCode);
        var share = (await owner.GetFromJsonAsync<ShareLinkResponse>($"/api/subjects/{subject.Id}/share-link"))!;
        var shareToken = new Uri(share.ShareUrl).Fragment["#shareToken=".Length..];
        student.DefaultRequestHeaders.Add("X-StudyGraph-Share-Token", shareToken);
        Assert.Equal(HttpStatusCode.Created, (await student.PostAsync(path, null)).StatusCode);
    }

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
        Assert.True(subjectResponse.StatusCode == HttpStatusCode.Created, string.Join('\n', (await subjectResponse.Content.ReadAsStringAsync()).Split('\n').Take(4)));
        var subject = (await subjectResponse.Content.ReadFromJsonAsync<SubjectResponse>())!;
        Assert.True(subject.CanManage);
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
