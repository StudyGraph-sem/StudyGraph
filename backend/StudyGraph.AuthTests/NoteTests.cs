using System.Net;
using System.Text.Json;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StudyGraph.Domain.Entities.Graph;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Domain.Entities;
using StudyGraph.Infrastructure.Persistence;
using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Testing;

namespace StudyGraph.AuthTests;

public sealed class NoteTests : IAsyncLifetime
{
    private PostgresTestDatabase database = null!;
    private readonly string jwtKey = Convert.ToBase64String(
        System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly string email = Guid.NewGuid().ToString("N") + "@example.com";

    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;

    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);

    public async Task InitializeAsync()
    {
        database = PostgresTestDatabase.FromConfiguration("notes");
        await database.InitializeAsync();
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Development");
            database.ConfigureHost(host);
            host.UseSetting("Jwt:Key", jwtKey);
            host.UseSetting("Jwt:Issuer", "StudyGraph");
            host.UseSetting("Jwt:Audience", "StudyGraph.Client");
            host.UseSetting("RabbitMq:Enabled", "false");
        });

        client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });

        await using (var context = Context())
        {
            context.Users.Add(new User
            {
                Id = ownerId,
                Email = email,
                DisplayName = "Owner",
                PasswordHash = "not-used",
                Role = "User",
                CreatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        SignIn();

        client.DefaultRequestHeaders.Add("Origin", "https://localhost");
        client.DefaultRequestHeaders.Add("X-StudyGraph-CSRF", "1");
    }

    public async Task DisposeAsync()
    {
        try
        {
            client?.Dispose();
            if (factory is not null) await factory.DisposeAsync();
        }
        finally
        {
            if (database is not null) await database.DisposeAsync();
        }
    }

    private AppDbContext Context() => database.CreateContext();

    private void SignIn()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = jwtKey,
                ["Jwt:Issuer"] = "StudyGraph",
                ["Jwt:Audience"] = "StudyGraph.Client"
            })
            .Build();

        var (token, _) = new JwtTokenService(config).GenerateAccessToken(
            new User
            {
                Id = ownerId,
                Email = email,
                Role = "User"
            });

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);
    }
    private async Task<Guid> CreateTopic()
    {
        var subjectId = Guid.NewGuid();
        var roadmapId = Guid.NewGuid();
        var topicId = Guid.NewGuid();

        await using var context = Context();

        context.Subjects.Add(new Subject
        {
            Id = subjectId,
            OwnerUserId = ownerId,
            Title = "Test subject",
            Visibility = SubjectVisibility.Private
        });

        context.Roadmaps.Add(new Roadmap
        {
            Id = roadmapId,
            SubjectId = subjectId,
            Title = "Test roadmap"
        });

        context.Topics.Add(new Topic
        {
            Id = topicId,
            RoadmapId = roadmapId,
            Title = "Test topic",
            ImportanceWeight = 1,
            StudyStatus = StudyStatus.NotStarted
        });

        await context.SaveChangesAsync();

        return topicId;
    }
    private async Task<Guid> CreateTopicAsync()
    {
        var subjectId = Guid.NewGuid();
        var roadmapId = Guid.NewGuid();
        var topicId = Guid.NewGuid();

        await using var context = Context();

        context.Subjects.Add(new Subject
        {
            Id = subjectId,
            OwnerUserId = ownerId,
            Title = "Test subject",
            Visibility = SubjectVisibility.Private
        });

        context.Roadmaps.Add(new Roadmap
        {
            Id = roadmapId,
            SubjectId = subjectId,
            Title = "Test roadmap"
        });

        context.Topics.Add(new Topic
        {
            Id = topicId,
            RoadmapId = roadmapId,
            Title = "Test topic",
            ImportanceWeight = 1,
            StudyStatus = StudyStatus.NotStarted
        });

        await context.SaveChangesAsync();

        return topicId;
    }
    [Fact]
    public async Task CreateNote_ReturnsCreatedNote()
    {
        // Arrange — готовим тему и запрос
        var topicId = await CreateTopic();

        var request = new CreateNoteRequest(
            "Test note",
            "This is test content"
        );

        // Act — отправляем POST-запрос
        var response = await client.PostAsJsonAsync(
            $"/api/topics/{topicId}/notes",
            request,
            json
        );

        // Assert — проверяем результат
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var note = await response.Content.ReadFromJsonAsync<NoteResponse>(json);

        Assert.NotNull(note);
        Assert.NotEqual(Guid.Empty, note.Id);
        Assert.Equal(topicId, note.TopicId);
        Assert.Equal("Test note", note.Title);
        Assert.Equal("This is test content", note.Content);

        Assert.NotNull(response.Headers.Location);
    }
    [Fact]
    public async Task NoteCrud_WorksCorrectly()
    {
        var topicId = await CreateTopicAsync();

        // Create
        var createResponse = await client.PostAsJsonAsync(
            $"/api/topics/{topicId}/notes",
            new CreateNoteRequest("First note", "Note content"),
            json);

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var created = await createResponse.Content
            .ReadFromJsonAsync<NoteResponse>(json);

        Assert.NotNull(created);
        Assert.Equal(topicId, created.TopicId);
        Assert.Equal("First note", created.Title);
        Assert.Equal("Note content", created.Content);

        // Read list
        var listResponse = await client.GetAsync(
            $"/api/topics/{topicId}/notes");

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

        var notes = await listResponse.Content
            .ReadFromJsonAsync<List<NoteResponse>>(json);

        Assert.NotNull(notes);
        Assert.Single(notes);

        // Read one
        var getResponse = await client.GetAsync(
            $"/api/topics/{topicId}/notes/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        // Update
        var updateResponse = await client.PutAsJsonAsync(
            $"/api/topics/{topicId}/notes/{created.Id}",
            new UpdateNoteRequest("Updated note", "Updated content"),
            json);

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updated = await updateResponse.Content
            .ReadFromJsonAsync<NoteResponse>(json);

        Assert.NotNull(updated);
        Assert.Equal("Updated note", updated.Title);
        Assert.Equal("Updated content", updated.Content);

        // Delete
        var deleteResponse = await client.DeleteAsync(
            $"/api/topics/{topicId}/notes/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        // Verify deletion
        var missingResponse = await client.GetAsync(
            $"/api/topics/{topicId}/notes/{created.Id}");

        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }
}