using System.Net;
using StudyGraph.Application.DTOs.Responses;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
using StudyGraph.Domain.Entities.Graph;
using StudyGraph.Infrastructure.Persistence;
using StudyGraph.Testing;

namespace StudyGraph.AuthTests;

public sealed class FileTests : IAsyncLifetime
{
    private PostgresTestDatabase database = null!;
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;
    private FakeFileStorage storage = null!;

    private readonly string key =
        Convert.ToBase64String(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));

    private readonly Guid ownerId = Guid.NewGuid();
    private readonly string email = Guid.NewGuid().ToString("N") + "@example.com";

    private readonly JsonSerializerOptions json =
        new(JsonSerializerDefaults.Web);

    public async Task InitializeAsync()
    {
        database = PostgresTestDatabase.FromConfiguration("files");
        await database.InitializeAsync();

        storage = new FakeFileStorage();

        factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(host =>
            {
                host.UseEnvironment("Development");
                database.ConfigureHost(host);

                host.UseSetting("Jwt:Key", key);
                host.UseSetting("Jwt:Issuer", "StudyGraph");
                host.UseSetting("Jwt:Audience", "StudyGraph.Client");

                host.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IFileStorage>();
                    services.AddSingleton<IFileStorage>(storage);
                });
            });

        client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = false
            });

        await using (var context = database.CreateContext())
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

        SignIn(ownerId);

        client.DefaultRequestHeaders.Add("Origin", "https://localhost");
        client.DefaultRequestHeaders.Add("X-StudyGraph-CSRF", "1");
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();

        if (factory is not null)
            await factory.DisposeAsync();

        if (database is not null)
            await database.DisposeAsync();
    }
    private async Task<(Guid TopicId, Guid NoteId)> CreateTopicWithNoteAsync()
    {
        var subjectId = Guid.NewGuid();
        var roadmapId = Guid.NewGuid();
        var topicId = Guid.NewGuid();
        var noteId = Guid.NewGuid();

        await using var context = database.CreateContext();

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
    [Fact]
    public async Task UploadsFileAndCreatesDatabaseRecords()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();

        var content = new ByteArrayContent(
            Encoding.UTF8.GetBytes("Test file content"));

        content.Headers.ContentType =
            new MediaTypeHeaderValue("text/plain");

        using var form = new MultipartFormDataContent();
        form.Add(content, "file", "test.txt");

        var response = await client.PostAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files",
            form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var file = await response.Content.ReadFromJsonAsync<FileResponse>(json);

        Assert.NotNull(file);
        Assert.NotEqual(Guid.Empty, file.Id);
        Assert.Equal("test.txt", file.FileName);
        Assert.Equal("text/plain", file.ContentType);
        Assert.Equal(17, file.SizeBytes);

        await using var context = database.CreateContext();

        var savedFile = await context.FileAssets
            .SingleOrDefaultAsync(x => x.Id == file.Id);

        Assert.NotNull(savedFile);
        Assert.Equal("test.txt", savedFile.FileName);

        var attachment = await context.NoteFiles
            .SingleOrDefaultAsync(x =>
                x.NoteId == noteId && x.FileId == file.Id);

        Assert.NotNull(attachment);
    }
    [Fact]
    public async Task DownloadsUploadedFileWithCorrectContent()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();

        var expectedContent = "File content for download";

        using var form = new MultipartFormDataContent();

        var fileContent = new ByteArrayContent(
            Encoding.UTF8.GetBytes(expectedContent));

        fileContent.Headers.ContentType =
            new MediaTypeHeaderValue("text/plain");

        form.Add(fileContent, "file", "download.txt");

        var uploadResponse = await client.PostAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files",
            form);

        Assert.Equal(HttpStatusCode.Created, uploadResponse.StatusCode);

        var uploadedFile =
            await uploadResponse.Content.ReadFromJsonAsync<FileResponse>(json);

        Assert.NotNull(uploadedFile);

        var downloadResponse = await client.GetAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files/{uploadedFile.Id}");

        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);

        Assert.Equal(
            "text/plain",
            downloadResponse.Content.Headers.ContentType?.MediaType);

        var actualContent =
            await downloadResponse.Content.ReadAsStringAsync();

        Assert.Equal(expectedContent, actualContent);
    }
    [Fact]
    public async Task DeletesFileAndDatabaseRecords()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();

        using var form = new MultipartFormDataContent();

        var content = new ByteArrayContent(
            Encoding.UTF8.GetBytes("File to delete"));

        content.Headers.ContentType =
            new MediaTypeHeaderValue("text/plain");

        form.Add(content, "file", "delete.txt");

        var uploadResponse = await client.PostAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files",
            form);

        Assert.Equal(HttpStatusCode.Created, uploadResponse.StatusCode);

        var file = await uploadResponse.Content.ReadFromJsonAsync<FileResponse>(json);
        Assert.NotNull(file);

        var deleteResponse = await client.DeleteAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files/{file.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        await using var context = database.CreateContext();

        Assert.False(await context.FileAssets.AnyAsync(x => x.Id == file.Id));

        Assert.False(await context.NoteFiles.AnyAsync(
            x => x.NoteId == noteId && x.FileId == file.Id));
    }
    [Fact]
    public async Task UploadsEmptyFile_ReturnsBadRequest()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();

        using var form = new MultipartFormDataContent();

        var content = new ByteArrayContent([]);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

        form.Add(content, "file", "empty.txt");

        var response = await client.PostAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files",
            form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
    [Fact]
    public async Task UploadsUnsupportedContentType_ReturnsBadRequest()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();

        using var form = new MultipartFormDataContent();

        var content = new ByteArrayContent(
            Encoding.UTF8.GetBytes("Some content"));

        content.Headers.ContentType =
            new MediaTypeHeaderValue("application/octet-stream");

        form.Add(content, "file", "file.bin");

        var response = await client.PostAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files",
            form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
    [Fact]
    public async Task UploadsOversizedFile_ReturnsBadRequest()
    {
        var (topicId, noteId) = await CreateTopicWithNoteAsync();

        var oversizedContent = new byte[10 * 1024 * 1024 + 1];

        using var form = new MultipartFormDataContent();

        var content = new ByteArrayContent(oversizedContent);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

        form.Add(content, "file", "large.txt");

        var response = await client.PostAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files",
            form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
    [Fact]
    public async Task OtherUserCannotDownloadFileFromPrivateTopic()
    {
        // Создаём тему и заметку от имени владельца.
        var (topicId, noteId) = await CreateTopicWithNoteAsync();

        using var form = new MultipartFormDataContent();

        var content = new ByteArrayContent(
            Encoding.UTF8.GetBytes("Private file"));

        content.Headers.ContentType =
            new MediaTypeHeaderValue("text/plain");

        form.Add(content, "file", "private.txt");

        var uploadResponse = await client.PostAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files",
            form);

        Assert.Equal(HttpStatusCode.Created, uploadResponse.StatusCode);

        var file = await uploadResponse.Content.ReadFromJsonAsync<FileResponse>(json);
        Assert.NotNull(file);

        // Создаём второго пользователя.
        var otherUserId = Guid.NewGuid();

        await using (var context = database.CreateContext())
        {
            context.Users.Add(new User
            {
                Id = otherUserId,
                Email = Guid.NewGuid().ToString("N") + "@example.com",
                DisplayName = "Other user",
                PasswordHash = "not-used",
                Role = "User",
                CreatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
        }

        // Переключаем авторизацию на другого пользователя.
        SignIn(otherUserId);

        var downloadResponse = await client.GetAsync(
            $"/api/topics/{topicId}/notes/{noteId}/files/{file.Id}");

        Assert.False(downloadResponse.IsSuccessStatusCode);
    }
    private void SignIn(Guid id)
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
                Role = "User"
            });

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);
    }
}