using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StudyGraph.Application.Graph.DTOs.Requests;
using StudyGraph.Application.Graph.DTOs.Responses;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Application.Graph.Services.Implementations;
using StudyGraph.Application.Graph.Services.Interfaces;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.GraphTests;

public class GraphCatalogEndpointTests
{
    private readonly Guid owner = Guid.NewGuid();
    private readonly Guid other = Guid.NewGuid();

    [Fact]
    public async Task ChatChecksAccessAndIncludesSelectedTopicInRequest()
    {
        var topics = new TestTopicRepository();
        var topic = new Topic { Id = Guid.NewGuid(), RoadmapId = Guid.NewGuid(), Title = "PostgreSQL", Description = "Индексы", ImportanceWeight = 1 };
        await topics.AddTopicAsync(topic, CancellationToken.None);
        var access = new ChatTestAccess();
        var handler = new ChatTestHandler();
        using var root = new GraphFactory(new TestCatalogRepository(), topics);
        using var factory = root.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ITopicAccessService>();
            services.AddSingleton<ITopicAccessService>(access);
            services.AddHttpClient("Ollama").ConfigurePrimaryHttpMessageHandler(() => handler);
        }));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Test-User", owner.ToString());
        var input = new { messages = new[] { new { role = "user", content = "Объясни" } } };

        access.Result = TopicAccessResult.Denied;
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/topics/{topic.Id}/chat", input)).StatusCode);
        Assert.Null(handler.Body);
        access.Result = TopicAccessResult.Allowed;
        var response = await client.PostAsJsonAsync($"/api/topics/{topic.Id}/chat", input);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var requestJson = JsonDocument.Parse(handler.Body!);
        var sent = requestJson.RootElement.GetProperty("messages");
        Assert.Contains("PostgreSQL", sent[0].GetProperty("content").GetString());
        Assert.Contains("Индексы", sent[0].GetProperty("content").GetString());
        Assert.Equal("Объясни", sent[1].GetProperty("content").GetString());
        using var responseJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Ответ", responseJson.RootElement.GetProperty("content").GetString());
    }

    private sealed class ChatTestAccess : ITopicAccessService
    {
        public TopicAccessResult Result { get; set; }
        public Task<TopicAccessResult> CheckAsync(Guid topicId, ClaimsPrincipal? user, TopicAccessOperation operation, Guid? shareToken, CancellationToken cancellationToken) => Task.FromResult(Result);
    }

    private sealed class ChatTestHandler : HttpMessageHandler
    {
        public string? Body { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { message = new { role = "assistant", content = "Ответ" } }) };
        }
    }

    [Fact]
    public async Task OwnerCanCreateReadUpdateAndDeleteSubjectAndRoadmap()
    {
        var repository = new TestCatalogRepository();
        using var factory = new GraphFactory(repository);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Test-User", owner.ToString());

        var created = await client.PostAsJsonAsync("/api/subjects", new SubjectInput("Backend", "private", "Course"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var subject = (await created.Content.ReadFromJsonAsync<SubjectResponse>())!;
        Assert.True(subject.CanManage);
        Assert.Equal(owner, repository.Subjects[subject.Id].OwnerUserId);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/subjects/{subject.Id}")).StatusCode);

        var updated = await client.PutAsJsonAsync($"/api/subjects/{subject.Id}", new SubjectInput("Backend updated", "private"));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("Backend updated", (await updated.Content.ReadFromJsonAsync<SubjectResponse>())!.Title);

        var createdRoadmap = await client.PostAsJsonAsync($"/api/subjects/{subject.Id}/roadmaps", new RoadmapInput("Basics"));
        Assert.Equal(HttpStatusCode.Created, createdRoadmap.StatusCode);
        var roadmap = (await createdRoadmap.Content.ReadFromJsonAsync<RoadmapResponse>())!;
        Assert.Equal(subject.Id, roadmap.SubjectId);
        var list = await client.GetFromJsonAsync<RoadmapResponse[]>($"/api/subjects/{subject.Id}/roadmaps");
        Assert.Single(list!);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/roadmaps/{roadmap.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/roadmaps/{roadmap.Id}", new RoadmapInput("Advanced"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/subjects/{subject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/roadmaps/{roadmap.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/subjects/{subject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/subjects/{subject.Id}")).StatusCode);
    }

    [Fact]
    public async Task VisibilityAndOwnershipAreCheckedForSubjectAndRoadmap()
    {
        var repository = new TestCatalogRepository();
        var privateSubject = repository.AddSubject(owner, SubjectVisibility.Private);
        var publicSubject = repository.AddSubject(owner, SubjectVisibility.Public);
        var unlistedSubject = repository.AddSubject(owner, SubjectVisibility.Unlisted);
        var roadmap = repository.AddRoadmap(privateSubject.Id);
        using var factory = new GraphFactory(repository);
        using var guest = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var visitor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        visitor.DefaultRequestHeaders.Add("X-Test-User", other.ToString());
        admin.DefaultRequestHeaders.Add("X-Test-User", other.ToString());
        admin.DefaultRequestHeaders.Add("X-Test-Role", "Admin");

        var listed = await guest.GetFromJsonAsync<SubjectResponse[]>("/api/subjects");
        Assert.Equal(publicSubject.Id, Assert.Single(listed!).Id);
        Assert.False(listed![0].CanManage);
        Assert.False((await visitor.GetFromJsonAsync<SubjectResponse>($"/api/subjects/{publicSubject.Id}"))!.CanManage);
        Assert.True((await admin.GetFromJsonAsync<SubjectResponse>($"/api/subjects/{privateSubject.Id}"))!.CanManage);
        Assert.Contains("no-store", (await guest.GetAsync("/api/subjects")).Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/subjects/{privateSubject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.GetAsync($"/api/subjects/{unlistedSubject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.GetAsync($"/api/roadmaps/{roadmap.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/subjects/{publicSubject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/subjects", new SubjectInput("Title", "public"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.PutAsJsonAsync($"/api/subjects/{publicSubject.Id}", new SubjectInput("Changed", "public"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.PostAsJsonAsync($"/api/subjects/{publicSubject.Id}/roadmaps", new RoadmapInput("Changed"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/roadmaps/{roadmap.Id}")).StatusCode);
    }

    [Fact]
    public async Task UnlistedLinkProvidesReadOnlyAccessAndOldTokenStopsWorking()
    {
        var repository = new TestCatalogRepository();
        using var factory = new GraphFactory(repository);
        using var ownerClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var guest = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var visitor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        ownerClient.DefaultRequestHeaders.Add("X-Test-User", owner.ToString());
        visitor.DefaultRequestHeaders.Add("X-Test-User", other.ToString());

        var created = await ownerClient.PostAsJsonAsync("/api/subjects", new SubjectInput("Private link", "unlisted"));
        var subject = (await created.Content.ReadFromJsonAsync<SubjectResponse>())!;
        var responseJson = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain("shareToken", responseJson, StringComparison.OrdinalIgnoreCase);
        var share = await ownerClient.GetAsync($"/api/subjects/{subject.Id}/share-link");
        Assert.Equal(HttpStatusCode.OK, share.StatusCode);
        Assert.Contains("no-store", share.Headers.CacheControl!.ToString());
        var shareUrl = (await share.Content.ReadFromJsonAsync<ShareLinkResponse>())!.ShareUrl;
        var uri = new Uri(shareUrl);
        Assert.Equal($"/subjects/{subject.Id}", uri.AbsolutePath);
        var token = Guid.Parse(uri.Fragment["#shareToken=".Length..]);
        guest.DefaultRequestHeaders.Add("X-StudyGraph-Share-Token", token.ToString());
        visitor.DefaultRequestHeaders.Add("X-StudyGraph-Share-Token", token.ToString());
        var sharedSubject = await guest.GetAsync($"/api/subjects/{subject.Id}");
        Assert.Equal(HttpStatusCode.OK, sharedSubject.StatusCode);
        Assert.Contains("no-store", sharedSubject.Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/subjects/{subject.Id}/roadmaps")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PutAsJsonAsync($"/api/subjects/{subject.Id}", new SubjectInput("Changed", "unlisted"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.PutAsJsonAsync($"/api/subjects/{subject.Id}", new SubjectInput("Changed", "unlisted"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PutAsJsonAsync($"/api/subjects/{subject.Id}", new SubjectInput("Private", "private"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/subjects/{subject.Id}")).StatusCode);
        Assert.Null(repository.Subjects[subject.Id].ShareToken);
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PutAsJsonAsync($"/api/subjects/{subject.Id}", new SubjectInput("Shared again", "unlisted"))).StatusCode);
        Assert.NotEqual(token, repository.Subjects[subject.Id].ShareToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/subjects/{subject.Id}")).StatusCode);
    }

    [Fact]
    public async Task ValidationMissingResourcesAndRestrictedDeletionReturnExpectedStatuses()
    {
        var repository = new TestCatalogRepository();
        var subject = repository.AddSubject(owner, SubjectVisibility.Private);
        var roadmap = repository.AddRoadmap(subject.Id);
        repository.RoadmapsWithTopics.Add(roadmap.Id);
        using var factory = new GraphFactory(repository);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Test-User", owner.ToString());

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/subjects", new SubjectInput(" ", "private"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/subjects", new SubjectInput("Title", "other"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/subjects/{subject.Id}/roadmaps", new RoadmapInput(" "))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/roadmaps/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/roadmaps/{roadmap.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync($"/api/subjects/{subject.Id}/share-link")).StatusCode);
        using var malformed = new HttpRequestMessage(HttpMethod.Get, $"/api/subjects/{subject.Id}");
        malformed.Headers.Add("X-StudyGraph-Share-Token", "invalid");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(malformed)).StatusCode);
    }

    [Fact]
    public async Task InvalidAuthenticatedIdentityCannotCreateOrManageResources()
    {
        var repository = new TestCatalogRepository();
        var subject = repository.AddSubject(owner, SubjectVisibility.Private);
        using var factory = new GraphFactory(repository);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.Empty.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/subjects", new SubjectInput("Title", "private"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync($"/api/subjects/{subject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/subjects/{subject.Id}")).StatusCode);
    }

    [Fact]
    public async Task OpenApiIncludesCatalogEndpointsAndShareHeader()
    {
        using var factory = new GraphFactory(new TestCatalogRepository());
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.GetProperty("/api/subjects").TryGetProperty("post", out _));
        Assert.True(paths.GetProperty("/api/subjects/{subjectId}/roadmaps").TryGetProperty("post", out _));
        Assert.True(paths.GetProperty("/api/roadmaps/{roadmapId}").TryGetProperty("delete", out _));
        Assert.True(paths.GetProperty("/api/roadmaps/{roadmapId}/graph").TryGetProperty("get", out var graph));
        Assert.Contains(graph.GetProperty("parameters").EnumerateArray(), parameter => parameter.GetProperty("name").GetString() == "X-StudyGraph-Share-Token");
        Assert.True(paths.GetProperty("/api/subjects/{subjectId}/share-link").TryGetProperty("get", out _));
        var parameters = paths.GetProperty("/api/subjects/{subjectId}").GetProperty("get").GetProperty("parameters");
        Assert.Contains(parameters.EnumerateArray(), parameter =>
            parameter.GetProperty("name").GetString() == "X-StudyGraph-Share-Token" &&
            parameter.GetProperty("in").GetString() == "header");
    }

    [Fact]
    public async Task GraphResponseContainsTopicsLinksAndCalculatedCompletion()
    {
        var catalog = new TestCatalogRepository();
        var graph = new TestTopicRepository();
        var subject = catalog.AddSubject(owner, SubjectVisibility.Private);
        var roadmap = catalog.AddRoadmap(subject.Id);
        var otherRoadmap = catalog.AddRoadmap(subject.Id);
        using var factory = new GraphFactory(catalog, graph);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Test-User", owner.ToString());

        var emptyResponse = await client.GetAsync($"/api/roadmaps/{roadmap.Id}/graph");
        Assert.Equal(HttpStatusCode.OK, emptyResponse.StatusCode);
        Assert.Contains("no-store", emptyResponse.Headers.CacheControl!.ToString());
        var empty = (await emptyResponse.Content.ReadFromJsonAsync<RoadmapGraphResponse>())!;
        Assert.Equal(roadmap.Id, empty.RoadmapId);
        Assert.Empty(empty.Topics);
        Assert.Empty(empty.Links);
        Assert.False(empty.IsCompleted);

        async Task<TopicResponse> Create(Guid roadmapId, string title, int level) => (await (await client.PostAsJsonAsync($"/api/roadmaps/{roadmapId}/topics", new TopicInput(title, 1, PositionX: 10, PositionY: 20, Level: level))).Content.ReadFromJsonAsync<TopicResponse>())!;
        var parent = await Create(roadmap.Id, "Parent", 1);
        var child = await Create(roadmap.Id, "Child", 2);
        await Create(otherRoadmap.Id, "Other", 1);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/dependencies", new TopicLinkInput(parent.Id, child.Id))).StatusCode);
        var before = (await client.GetFromJsonAsync<RoadmapGraphResponse>($"/api/roadmaps/{roadmap.Id}/graph"))!;
        Assert.Equal(2, before.Topics.Count);
        Assert.False(before.IsCompleted);
        Assert.All(before.Topics, topic => Assert.False(topic.IsCompleted));
        var link = Assert.Single(before.Links);
        Assert.Equal(parent.Id, link.ParentTopicId);
        Assert.Equal(child.Id, link.ChildTopicId);
        var childResponse = Assert.Single(before.Topics, topic => topic.Id == child.Id);
        Assert.Equal(2, childResponse.Level);
        Assert.Equal(10, childResponse.PositionX);
        Assert.Equal(20, childResponse.PositionY);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/topics/{child.Id}/status", new TopicStatusInput("completed"))).StatusCode);
        var after = (await client.GetFromJsonAsync<RoadmapGraphResponse>($"/api/roadmaps/{roadmap.Id}/graph"))!;
        Assert.True(after.IsCompleted);
        Assert.All(after.Topics, topic => Assert.True(topic.IsCompleted));
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/topics/{child.Id}/status", new TopicStatusInput("not_started"))).StatusCode);
        Assert.False((await client.GetFromJsonAsync<RoadmapGraphResponse>($"/api/roadmaps/{roadmap.Id}/graph"))!.IsCompleted);
    }

    [Fact]
    public async Task GraphResponseRespectsSubjectVisibilityAndShareLink()
    {
        var catalog = new TestCatalogRepository();
        var graph = new TestTopicRepository();
        var privateSubject = catalog.AddSubject(owner, SubjectVisibility.Private);
        var unlisted = catalog.AddSubject(owner, SubjectVisibility.Unlisted);
        var publicSubject = catalog.AddSubject(owner, SubjectVisibility.Public);
        var privateRoadmap = catalog.AddRoadmap(privateSubject.Id);
        var sharedRoadmap = catalog.AddRoadmap(unlisted.Id);
        var publicRoadmap = catalog.AddRoadmap(publicSubject.Id);
        using var factory = new GraphFactory(catalog, graph);
        using var guest = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/roadmaps/{privateRoadmap.Id}/graph")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/roadmaps/{sharedRoadmap.Id}/graph")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/roadmaps/{publicRoadmap.Id}/graph")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/roadmaps/{Guid.NewGuid()}/graph")).StatusCode);
        guest.DefaultRequestHeaders.Add("X-StudyGraph-Share-Token", unlisted.ShareToken.ToString());
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/roadmaps/{sharedRoadmap.Id}/graph")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/roadmaps/{privateRoadmap.Id}/graph")).StatusCode);
        using var invalid = new HttpRequestMessage(HttpMethod.Get, $"/api/roadmaps/{sharedRoadmap.Id}/graph");
        invalid.Headers.Add("X-StudyGraph-Share-Token", "invalid");
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.SendAsync(invalid)).StatusCode);
    }

    [Fact]
    public async Task CompletingLeafTopicsUpdatesAncestorsAndReopeningRecalculatesThem()
    {
        var catalog = new TestCatalogRepository();
        var graph = new TestTopicRepository();
        var subject = catalog.AddSubject(owner, SubjectVisibility.Private);
        var roadmap = catalog.AddRoadmap(subject.Id);
        using var factory = new GraphFactory(catalog, graph);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Test-User", owner.ToString());

        async Task<TopicResponse> CreateTopic(string title) => (await (await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/topics", new TopicInput(title, 1))).Content.ReadFromJsonAsync<TopicResponse>())!;
        var root = await CreateTopic("Root");
        var branch = await CreateTopic("Branch");
        var first = await CreateTopic("First");
        var second = await CreateTopic("Second");
        foreach (var (parent, child) in new[] { (root.Id, branch.Id), (branch.Id, first.Id), (branch.Id, second.Id) })
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/dependencies", new TopicLinkInput(parent, child))).StatusCode);

        var completed = await client.PatchAsJsonAsync($"/api/topics/{first.Id}/status", new TopicStatusInput("completed"));
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        var response = (await completed.Content.ReadFromJsonAsync<TopicResponse>())!;
        Assert.Equal("completed", response.StudyStatus);
        Assert.True(response.IsCompleted);
        Assert.False((await client.GetFromJsonAsync<TopicResponse>($"/api/topics/{root.Id}"))!.IsCompleted);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/topics/{second.Id}/status", new TopicStatusInput("completed"))).StatusCode);
        Assert.True((await client.GetFromJsonAsync<TopicResponse>($"/api/topics/{branch.Id}"))!.IsCompleted);
        Assert.True((await client.GetFromJsonAsync<TopicResponse>($"/api/topics/{root.Id}"))!.IsCompleted);
        Assert.True(new TopicCompletionCalculator().Calculate(roadmap.Id, await graph.ListTopicsAsync(roadmap.Id, default), await graph.ListLinksAsync(roadmap.Id, default)).IsRoadmapCompleted);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/topics/{first.Id}/status", new TopicStatusInput("in_progress"))).StatusCode);
        Assert.False((await client.GetFromJsonAsync<TopicResponse>($"/api/topics/{root.Id}"))!.IsCompleted);
        Assert.False(new TopicCompletionCalculator().Calculate(roadmap.Id, await graph.ListTopicsAsync(roadmap.Id, default), await graph.ListLinksAsync(roadmap.Id, default)).IsRoadmapCompleted);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/topics/{first.Id}/status", new TopicStatusInput("not_started"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync($"/api/topics/{branch.Id}/status", new TopicStatusInput("completed"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync($"/api/topics/{first.Id}/status", new TopicStatusInput("invalid"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsJsonAsync($"/api/topics/{Guid.NewGuid()}/status", new TopicStatusInput("completed"))).StatusCode);
    }

    [Fact]
    public async Task StatusChangeRequiresOwnerOrAdmin()
    {
        var catalog = new TestCatalogRepository();
        var graph = new TestTopicRepository();
        var subject = catalog.AddSubject(owner, SubjectVisibility.Unlisted);
        var roadmap = catalog.AddRoadmap(subject.Id);
        using var factory = new GraphFactory(catalog, graph);
        using var ownerClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var visitor = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var guest = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        ownerClient.DefaultRequestHeaders.Add("X-Test-User", owner.ToString());
        visitor.DefaultRequestHeaders.Add("X-Test-User", other.ToString());
        visitor.DefaultRequestHeaders.Add("X-StudyGraph-Share-Token", subject.ShareToken.ToString());
        admin.DefaultRequestHeaders.Add("X-Test-User", other.ToString());
        admin.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        var topic = (await (await ownerClient.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/topics", new TopicInput("Topic", 1))).Content.ReadFromJsonAsync<TopicResponse>())!;
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PatchAsJsonAsync($"/api/topics/{topic.Id}/status", new TopicStatusInput("completed"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.PatchAsJsonAsync($"/api/topics/{topic.Id}/status", new TopicStatusInput("completed"))).StatusCode);
        Assert.False((await ownerClient.GetFromJsonAsync<TopicResponse>($"/api/topics/{topic.Id}"))!.IsCompleted);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsJsonAsync($"/api/topics/{topic.Id}/status", new TopicStatusInput("completed"))).StatusCode);
    }

    [Fact]
    public async Task TopicsAndLinksRespectHierarchyAndAccess()
    {
        var catalog = new TestCatalogRepository();
        var graph = new TestTopicRepository();
        var subject = catalog.AddSubject(owner, SubjectVisibility.Unlisted);
        var roadmap = catalog.AddRoadmap(subject.Id);
        using var factory = new GraphFactory(catalog, graph);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var guest = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Test-User", owner.ToString());
        var create = await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/topics", new TopicInput("Parent", 1, Level: 1));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var parent = (await create.Content.ReadFromJsonAsync<TopicResponse>())!;
        Assert.Equal(1, parent.Level);
        var child = (await (await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/topics", new TopicInput("Child", 2, Level: 2))).Content.ReadFromJsonAsync<TopicResponse>())!;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/topics", new TopicInput("Invalid", 1, Level: 0))).StatusCode);
        var updated = await client.PutAsJsonAsync($"/api/topics/{child.Id}", new TopicInput("Updated", 3, PositionX: 4, Level: 3));
        Assert.Equal(3, (await updated.Content.ReadFromJsonAsync<TopicResponse>())!.Level);
        var link = new TopicLinkInput(parent.Id, child.Id);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/dependencies", link)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/dependencies", link)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/dependencies", new TopicLinkInput(child.Id, parent.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/roadmaps/{roadmap.Id}/dependencies", new TopicLinkInput(parent.Id, Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/topics/{parent.Id}")).StatusCode);
        guest.DefaultRequestHeaders.Add("X-StudyGraph-Share-Token", subject.ShareToken.ToString());
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/topics/{parent.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/roadmaps/{roadmap.Id}/dependencies")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.DeleteAsync($"/api/topics/{parent.Id}")).StatusCode);
        Assert.Equal(2, (await client.GetFromJsonAsync<TopicResponse[]>($"/api/roadmaps/{roadmap.Id}/topics"))!.Length);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/roadmaps/{roadmap.Id}/dependencies/{parent.Id}/{child.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/topics/{child.Id}")).StatusCode);
    }

    private sealed class GraphFactory(TestCatalogRepository repository, TestTopicRepository? topicRepository = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("RabbitMq:Enabled", "false");
            builder.UseSetting("Notifications:WorkerEnabled", "false");
            builder.UseSetting("Jwt:Key", "test-signing-key-1234567890-abcdefgh");
            builder.UseSetting("Jwt:Issuer", "StudyGraph");
            builder.UseSetting("Jwt:Audience", "StudyGraph.Client");
            builder.UseSetting("Frontend:Origin", "https://study.example");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IGraphCatalogRepository>();
                services.AddSingleton<IGraphCatalogRepository>(repository);
                if (topicRepository is not null)
                {
                    services.RemoveAll<IGraphTopicRepository>();
                    services.AddSingleton<IGraphTopicRepository>(topicRepository);
                }
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "GraphTest";
                    options.DefaultChallengeScheme = "GraphTest";
                    options.DefaultForbidScheme = "GraphTest";
                }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("GraphTest", _ => { });
            });
        }
    }

    private sealed class TestTopicRepository : IGraphTopicRepository
    {
        private readonly Dictionary<Guid, Topic> topics = [];
        private readonly List<TopicDependency> links = [];
        public Task<Topic?> FindTopicAsync(Guid id, CancellationToken ct) => Task.FromResult(topics.GetValueOrDefault(id));
        public Task<IReadOnlyList<Topic>> ListTopicsAsync(Guid id, CancellationToken ct) => Task.FromResult<IReadOnlyList<Topic>>(topics.Values.Where(x => x.RoadmapId == id).ToArray());
        public Task<IReadOnlyList<TopicDependency>> ListLinksAsync(Guid id, CancellationToken ct) => Task.FromResult<IReadOnlyList<TopicDependency>>(links.Where(x => x.RoadmapId == id).ToArray());
        public async Task<RoadmapGraphData> GetGraphAsync(Guid id, CancellationToken ct) => new(await ListTopicsAsync(id, ct), await ListLinksAsync(id, ct));
        public Task<bool> AddTopicAsync(Topic topic, CancellationToken ct) { topics.Add(topic.Id, topic); return Task.FromResult(true); }
        public Task<bool> UpdateTopicAsync(Topic topic, CancellationToken ct) => Task.FromResult(topics.ContainsKey(topic.Id));
        public Task<TopicStatusUpdateResult> UpdateLeafStatusAsync(Topic topic, StudyStatus status, CancellationToken ct)
        {
            if (!topics.ContainsKey(topic.Id)) return Task.FromResult(TopicStatusUpdateResult.NotFound);
            if (links.Any(link => link.RoadmapId == topic.RoadmapId && link.PrerequisiteTopicId == topic.Id)) return Task.FromResult(TopicStatusUpdateResult.HasChildren);
            topic.StudyStatus = status;
            return Task.FromResult(TopicStatusUpdateResult.Updated);
        }
        public Task<bool> DeleteTopicAsync(Topic topic, CancellationToken ct) { links.RemoveAll(x => x.TopicId == topic.Id || x.PrerequisiteTopicId == topic.Id); return Task.FromResult(topics.Remove(topic.Id)); }
        public Task<TopicHierarchyResult> AddLinkAsync(TopicDependency link, CancellationToken ct)
        {
            var result = new TopicHierarchyValidator().Validate(link, topics.Values.Where(x => x.RoadmapId == link.RoadmapId).ToArray(), links.Where(x => x.RoadmapId == link.RoadmapId).ToArray());
            if (result.IsValid) links.Add(link);
            return Task.FromResult(result);
        }
        public Task<bool> DeleteLinkAsync(TopicDependency link, CancellationToken ct) => Task.FromResult(links.RemoveAll(x => x.RoadmapId == link.RoadmapId && x.TopicId == link.TopicId && x.PrerequisiteTopicId == link.PrerequisiteTopicId) > 0);
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-User", out var id))
                return Task.FromResult(AuthenticateResult.NoResult());
            var role = Request.Headers.TryGetValue("X-Test-Role", out var value) ? value.ToString() : "User";
            var identity = new ClaimsIdentity([new Claim("sub", id.ToString()), new Claim(ClaimTypes.Role, role)], Scheme.Name);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }

    private sealed class TestCatalogRepository : IGraphCatalogRepository
    {
        public Dictionary<Guid, Subject> Subjects { get; } = [];
        public Dictionary<Guid, Roadmap> Roadmaps { get; } = [];
        public HashSet<Guid> RoadmapsWithTopics { get; } = [];

        public Subject AddSubject(Guid ownerId, SubjectVisibility visibility)
        {
            var subject = new Subject { Id = Guid.NewGuid(), OwnerUserId = ownerId, Title = "Subject", Visibility = visibility, ShareToken = visibility == SubjectVisibility.Unlisted ? Guid.NewGuid() : null };
            Subjects.Add(subject.Id, subject);
            return subject;
        }

        public Roadmap AddRoadmap(Guid subjectId)
        {
            var roadmap = new Roadmap { Id = Guid.NewGuid(), SubjectId = subjectId, Title = "Roadmap" };
            Roadmaps.Add(roadmap.Id, roadmap);
            return roadmap;
        }

        public Task<IReadOnlyList<Subject>> ListSubjectsAsync(Guid[] ownerIds, bool isAdmin, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Subject>>(Subjects.Values.Where(subject => isAdmin || subject.Visibility == SubjectVisibility.Public || ownerIds.Contains(subject.OwnerUserId)).ToArray());
        public Task<Subject?> FindSubjectAsync(Guid id, CancellationToken ct) => Task.FromResult(Subjects.GetValueOrDefault(id));
        public Task<bool> AddSubjectAsync(Subject subject, CancellationToken ct) { Subjects.Add(subject.Id, subject); return Task.FromResult(true); }
        public Task<bool> DeleteSubjectAsync(Subject subject, CancellationToken ct) =>
            Task.FromResult(!Roadmaps.Values.Any(roadmap => roadmap.SubjectId == subject.Id) && Subjects.Remove(subject.Id));
        public Task<IReadOnlyList<Roadmap>> ListRoadmapsAsync(Guid subjectId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Roadmap>>(Roadmaps.Values.Where(roadmap => roadmap.SubjectId == subjectId).ToArray());
        public Task<Roadmap?> FindRoadmapAsync(Guid id, CancellationToken ct) => Task.FromResult(Roadmaps.GetValueOrDefault(id));
        public Task<bool> AddRoadmapAsync(Roadmap roadmap, CancellationToken ct) { Roadmaps.Add(roadmap.Id, roadmap); return Task.FromResult(true); }
        public Task<bool> DeleteRoadmapAsync(Roadmap roadmap, CancellationToken ct) =>
            Task.FromResult(!RoadmapsWithTopics.Contains(roadmap.Id) && Roadmaps.Remove(roadmap.Id));
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
