
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Domain.Entities;
using StudyGraph.Domain.Entities.Graph;
using StudyGraph.Infrastructure.Persistence;
using StudyGraph.Testing;

namespace StudyGraph.AuthTests;

public sealed class CustomFieldTests : IAsyncLifetime
{
    private PostgresTestDatabase database = null!;
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;

    private readonly string key =
        Convert.ToBase64String(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));

    private readonly Guid ownerId = Guid.NewGuid();
    private readonly string email = Guid.NewGuid().ToString("N") + "@example.com";

    private readonly JsonSerializerOptions json =
        new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };

    public async Task InitializeAsync()
    {
        database = PostgresTestDatabase.FromConfiguration("customfields");
        await database.InitializeAsync();

        factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(host =>
            {
                host.UseEnvironment("Development");
                database.ConfigureHost(host);

                host.UseSetting("Jwt:Key", key);
                host.UseSetting("Jwt:Issuer", "StudyGraph");
                host.UseSetting("Jwt:Audience", "StudyGraph.Client");
            });

        client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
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
                DisplayName = "Test owner",
                PasswordHash = "not-used",
                Role = "User",
                CreatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        SignIn(ownerId, "User");

        client.DefaultRequestHeaders.Add("Origin", "https://localhost");
        client.DefaultRequestHeaders.Add("X-StudyGraph-CSRF", "1");
    }

    public async Task DisposeAsync()
    {
        try
        {
            client?.Dispose();

            if (factory is not null)
                await factory.DisposeAsync();
        }
        finally
        {
            if (database is not null)
                await database.DisposeAsync();
        }
    }

    private AppDbContext Context() => database.CreateContext();

    private void SignIn(Guid id, string role)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = key,
                ["Jwt:Issuer"] = "StudyGraph",
                ["Jwt:Audience"] = "StudyGraph.Client"
            })
            .Build();

        var (token, _) = new JwtTokenService(config)
            .GenerateAccessToken(new User
            {
                Id = id,
                Email = email,
                Role = role
            });

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<(Guid TopicId, Guid NoteId)> CreateTopicWithNoteAsync()
    {
        var subjectId = Guid.NewGuid();
        var roadmapId = Guid.NewGuid();
        var topicId = Guid.NewGuid();
        var noteId = Guid.NewGuid();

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
            StudyStatus = StudyStatus.NotStarted,
            ImportanceWeight = 1
        });

        context.Notes.Add(new Note
        {
            Id = noteId,
            TopicId = topicId,
            Title = "Test note",
            Content = "Test content",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });

        await context.SaveChangesAsync();

        return (topicId, noteId);
    }

    private async Task<CustomFieldDefinitionResponse> CreateDefinitionAsync(
        Guid topicId,
        string title = "Difficulty",
        CustomFieldType type = CustomFieldType.Text)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/topics/{topicId}/custom-fields",
            new CreateCustomFieldDefinitionRequest(title, type),
            json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content
            .ReadFromJsonAsync<CustomFieldDefinitionResponse>(json))!;
    }

    [Fact]
    public async Task CreatesAndReadsDefinition()
    {
        var (topicId, _) = await CreateTopicWithNoteAsync();

        var created = await CreateDefinitionAsync(
            topicId, "Difficulty", CustomFieldType.Text);

        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal(topicId, created.TopicId);
        Assert.Equal("Difficulty", created.Title);
        Assert.Equal(CustomFieldType.Text, created.Type);

        var response = await client.GetAsync(
            $"/api/topics/{topicId}/custom-fields/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var definition = await response.Content
            .ReadFromJsonAsync<CustomFieldDefinitionResponse>(json);

        Assert.Equal(created, definition);
    }

    [Fact]
    public async Task UpdatesAndDeletesDefinition()
    {
        var (topicId, _) = await CreateTopicWithNoteAsync();
        var created = await CreateDefinitionAsync(topicId);

        var updateResponse = await client.PutAsJsonAsync(
            $"/api/topics/{topicId}/custom-fields/{created.Id}",
            new UpdateCustomFieldDefinitionRequest(
                "Updated difficulty",
                CustomFieldType.Number),
            json);

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updated = await updateResponse.Content
            .ReadFromJsonAsync<CustomFieldDefinitionResponse>(json);

        Assert.Equal("Updated difficulty", updated!.Title);
        Assert.Equal(CustomFieldType.Number, updated.Type);

        var deleteResponse = await client.DeleteAsync(
            $"/api/topics/{topicId}/custom-fields/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var getResponse = await client.GetAsync(
            $"/api/topics/{topicId}/custom-fields/{created.Id}");

        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task SetsAndReadsValue()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();
        var definition = await CreateDefinitionAsync(topicId);

        var setResponse = await client.PutAsJsonAsync(
            $"/api/topics/{topicId}/custom-fields/notes/{noteId}/values/{definition.Id}",
            new SetCustomFieldValueRequest("Important"),
            json);

        Assert.Equal(HttpStatusCode.OK, setResponse.StatusCode);

        var saved = await setResponse.Content
            .ReadFromJsonAsync<CustomFieldValueResponse>(json);

        Assert.NotNull(saved);
        Assert.Equal(noteId, saved.NoteId);
        Assert.Equal(definition.Id, saved.CustomFieldDefinitionId);
        Assert.Equal("Important", saved.Value);

        var getResponse = await client.GetAsync(
            $"/api/topics/{topicId}/custom-fields/notes/{noteId}/values");

        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        var values = await getResponse.Content
            .ReadFromJsonAsync<List<CustomFieldValueResponse>>(json);

        var value = Assert.Single(values!);
        Assert.Equal("Important", value.Value);
    }
    [Fact]
    public async Task UpdatesExistingValueInsteadOfCreatingDuplicate()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();
        var definition = await CreateDefinitionAsync(topicId);

        var url =
            $"/api/topics/{topicId}/custom-fields/notes/{noteId}/values/{definition.Id}";

        var firstResponse = await client.PutAsJsonAsync(
            url,
            new SetCustomFieldValueRequest("First"),
            json);

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

        var first = (await firstResponse.Content
            .ReadFromJsonAsync<CustomFieldValueResponse>(json))!;

        var secondResponse = await client.PutAsJsonAsync(
            url,
            new SetCustomFieldValueRequest("Second"),
            json);

        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);

        var second = (await secondResponse.Content
            .ReadFromJsonAsync<CustomFieldValueResponse>(json))!;

        Assert.Equal(first.Id, second.Id);
        Assert.Equal("Second", second.Value);

        var getResponse = await client.GetAsync(
            $"/api/topics/{topicId}/custom-fields/notes/{noteId}/values");

        var values = (await getResponse.Content
            .ReadFromJsonAsync<List<CustomFieldValueResponse>>(json))!;

        Assert.Single(values);
        Assert.Equal("Second", values[0].Value);
    }

    [Fact]
    public async Task RejectsValueThatDoesNotMatchFieldType()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();
        var definition = await CreateDefinitionAsync(
            topicId, "Score", CustomFieldType.Number);

        var response = await client.PutAsJsonAsync(
            $"/api/topics/{topicId}/custom-fields/notes/{noteId}/values/{definition.Id}",
            new SetCustomFieldValueRequest("not-a-number"),
            json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var getResponse = await client.GetAsync(
            $"/api/topics/{topicId}/custom-fields/notes/{noteId}/values");

        var values = await getResponse.Content
            .ReadFromJsonAsync<List<CustomFieldValueResponse>>(json);

        Assert.Empty(values!);
    }
    [Theory]
    [InlineData("true", HttpStatusCode.OK)]
    [InlineData("false", HttpStatusCode.OK)]
    [InlineData("yes", HttpStatusCode.BadRequest)]
    [InlineData("1", HttpStatusCode.BadRequest)]
    public async Task ValidatesBooleanValues(string value, HttpStatusCode expectedStatus)
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();
        var definition = await CreateDefinitionAsync(
            topicId, "Completed", CustomFieldType.Boolean);

        var response = await client.PutAsJsonAsync(
            $"/api/topics/{topicId}/custom-fields/notes/{noteId}/values/{definition.Id}",
            new SetCustomFieldValueRequest(value),
            json);

        Assert.Equal(expectedStatus, response.StatusCode);
    }
    [Fact]
    public async Task DeletesCustomFieldValue()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();
        var definition = await CreateDefinitionAsync(topicId);

        var url =
            $"/api/topics/{topicId}/custom-fields/notes/{noteId}/values/{definition.Id}";

        var setResponse = await client.PutAsJsonAsync(
            url, new SetCustomFieldValueRequest("Important"), json);

        Assert.Equal(HttpStatusCode.OK, setResponse.StatusCode);

        var deleteResponse = await client.DeleteAsync(url);

        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var getResponse = await client.GetAsync(
            $"/api/topics/{topicId}/custom-fields/notes/{noteId}/values");

        var values = (await getResponse.Content
            .ReadFromJsonAsync<List<CustomFieldValueResponse>>(json))!;

        Assert.Empty(values);
    }
    [Fact]
    public async Task FiltersNotesByCustomFieldValue()
    {
        var (topicId, firstNoteId) = await CreateTopicWithNoteAsync();

        var secondNoteId = Guid.NewGuid();

        await using (var context = Context())
        {
            context.Notes.Add(new Note
            {
                Id = secondNoteId,
                TopicId = topicId,
                Title = "Second note",
                Content = "Other content",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        var definition = await CreateDefinitionAsync(topicId);

        var valueUrl =
            $"/api/topics/{topicId}/custom-fields/notes/{firstNoteId}/values/{definition.Id}";

        await client.PutAsJsonAsync(
            valueUrl, new SetCustomFieldValueRequest("Important"), json);

        await client.PutAsJsonAsync(
            $"/api/topics/{topicId}/custom-fields/notes/{secondNoteId}/values/{definition.Id}",
            new SetCustomFieldValueRequest("Normal"), json);

        var response = await client.GetAsync(
            $"/api/topics/{topicId}/custom-fields/{definition.Id}/notes?value=Important");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var notes = (await response.Content
            .ReadFromJsonAsync<List<NoteResponse>>(json))!;

        var note = Assert.Single(notes);
        Assert.Equal(firstNoteId, note.Id);
    }
    [Fact]
    public async Task CannotModifyAnotherUsersCustomFields()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();

        var otherId = Guid.NewGuid();

        await using (var context = Context())
        {
            context.Users.Add(new User
            {
                Id = otherId,
                Email = Guid.NewGuid().ToString("N") + "@example.com",
                DisplayName = "Other user",
                PasswordHash = "unused",
                Role = "User",
                CreatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        SignIn(otherId, "User");

        var response = await client.PostAsJsonAsync(
            $"/api/topics/{topicId}/custom-fields",
            new CreateCustomFieldDefinitionRequest("Difficulty", CustomFieldType.Text),
            json);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        SignIn(ownerId, "User");

        var getResponse = await client.GetAsync(
            $"/api/topics/{topicId}/custom-fields");

        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
    }
    [Fact]
    public async Task RejectsInvalidCustomFieldType()
    {
        var (topicId, _) = await CreateTopicWithNoteAsync();

        var response = await client.PostAsJsonAsync(
            $"/api/topics/{topicId}/custom-fields",
            new { title = "Invalid field", type = 999 },
            json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
