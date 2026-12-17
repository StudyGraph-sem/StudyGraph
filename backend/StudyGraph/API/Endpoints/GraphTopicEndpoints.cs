using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.DTOs.Requests;
using StudyGraph.Application.Graph.DTOs.Responses;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Application.Graph.Services.Implementations;
using StudyGraph.Application.Graph.Validation;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.API.Endpoints;

public static class GraphTopicEndpoints
{
    private const string ShareHeader = "X-StudyGraph-Share-Token";

    public static IEndpointRouteBuilder MapGraphTopicEndpoints(this IEndpointRouteBuilder app)
    {
        var roadmaps = app.MapGroup("/api/roadmaps/{roadmapId:guid}");
        roadmaps.MapGet("/topics", ListTopics).WithTags("Topics").WithName("ListTopics").Produces<TopicResponse[]>().Produces(400).Produces(403).Produces(404);
        roadmaps.MapPost("/topics", CreateTopic).WithTags("Topics").RequireAuthorization().WithName("CreateTopic").Produces<TopicResponse>(201).ProducesValidationProblem().Produces(401).Produces(403).Produces(404);
        roadmaps.MapGet("/dependencies", ListLinks).WithTags("Links").WithName("ListTopicLinks").Produces<TopicLinkResponse[]>().Produces(400).Produces(403).Produces(404);
        roadmaps.MapPost("/dependencies", CreateLink).WithTags("Links").RequireAuthorization().WithName("CreateTopicLink").Produces<TopicLinkResponse>(201).ProducesValidationProblem().Produces(401).Produces(403).Produces(404).Produces(409);
        roadmaps.MapDelete("/dependencies/{parentTopicId:guid}/{childTopicId:guid}", DeleteLink).WithTags("Links").RequireAuthorization().WithName("DeleteTopicLink").Produces(204).Produces(401).Produces(403).Produces(404);
        roadmaps.MapGet("/graph", GetRoadmapGraph).WithTags("Graph").WithName("GetRoadmapGraph").Produces<RoadmapGraphResponse>().Produces(400).Produces(403).Produces(404);
        roadmaps.MapPost("/copy", CopyRoadmap).WithTags("Roadmaps").RequireAuthorization().WithName("CopyRoadmap").Produces<RoadmapCopyResponse>(201).Produces(400).Produces(401).Produces(403).Produces(404);
        var topics = app.MapGroup("/api/topics").WithTags("Topics");
        topics.MapGet("/{topicId:guid}", GetTopic).WithName("GetTopic").Produces<TopicResponse>().Produces(400).Produces(403).Produces(404);
        topics.MapPut("/{topicId:guid}", UpdateTopic).RequireAuthorization().WithName("UpdateTopic").Produces<TopicResponse>().ProducesValidationProblem().Produces(401).Produces(403).Produces(404);
        topics.MapPatch("/{topicId:guid}/status", UpdateLeafTopicStatus).RequireAuthorization().WithName("UpdateLeafTopicStatus").Produces<TopicResponse>().ProducesValidationProblem().Produces(401).Produces(403).Produces(404).Produces(409);
        topics.MapDelete("/{topicId:guid}", DeleteTopic).RequireAuthorization().WithName("DeleteTopic").Produces(204).Produces(401).Produces(403).Produces(404).Produces(409);
        return app;
    }

    private static async Task<IResult?> CheckAccess(Guid roadmapId, HttpContext context, string? shareToken, bool write, IGraphCatalogRepository catalog, CancellationToken ct)
    {
        Guid? token = null;
        if (shareToken is not null)
        {
            if (!Guid.TryParse(shareToken, out var parsed) || parsed == Guid.Empty) return Results.BadRequest();
            token = parsed;
        }
        if (write && SubjectAccessPolicy.UserIds(context.User).Length == 0) return Results.Unauthorized();
        var roadmap = await catalog.FindRoadmapAsync(roadmapId, ct);
        if (roadmap is null) return Results.NotFound();
        var subject = await catalog.FindSubjectAsync(roadmap.SubjectId, ct);
        if (subject is null) return Results.NotFound();
        var allowed = write ? SubjectAccessPolicy.CanManage(subject.OwnerUserId, context.User) :
            SubjectAccessPolicy.CanRead(subject.OwnerUserId, subject.Visibility, subject.ShareToken, context.User, token);
        return allowed ? null : Results.Forbid();
    }

    private static async Task<IResult> ListTopics(Guid roadmapId, HttpContext context, [FromHeader(Name = ShareHeader)] string? shareToken, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var denied = await CheckAccess(roadmapId, context, shareToken, false, catalog, ct);
        if (denied is not null) return denied;
        var topics = await repository.ListTopicsAsync(roadmapId, ct);
        var links = await repository.ListLinksAsync(roadmapId, ct);
        var completed = new TopicCompletionCalculator().Calculate(roadmapId, topics, links).CompletedTopics;
        return Results.Ok(topics.Select(topic => ToResponse(topic, completed[topic.Id])).ToArray());
    }

    private static async Task<IResult> GetRoadmapGraph(Guid roadmapId, HttpContext context, [FromHeader(Name = ShareHeader)] string? shareToken, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var denied = await CheckAccess(roadmapId, context, shareToken, false, catalog, ct);
        if (denied is not null) return denied;
        var graph = await repository.GetGraphAsync(roadmapId, ct);
        var completion = new TopicCompletionCalculator().Calculate(roadmapId, graph.Topics, graph.Links);
        return Results.Ok(new RoadmapGraphResponse(roadmapId,
            graph.Topics.Select(topic => ToResponse(topic, completion.CompletedTopics[topic.Id])).ToArray(),
            graph.Links.Select(ToResponse).ToArray(), completion.IsRoadmapCompleted));
    }

    private static async Task<IResult> CopyRoadmap(Guid roadmapId, HttpContext context, [FromHeader(Name = ShareHeader)] string? shareToken, IRoadmapCopyRepository repository, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var ownerIds = SubjectAccessPolicy.UserIds(context.User);
        if (ownerIds.Length != 1) return Results.Unauthorized();
        Guid? token = null;
        if (shareToken is not null)
        {
            if (!Guid.TryParse(shareToken, out var parsed) || parsed == Guid.Empty) return Results.BadRequest();
            token = parsed;
        }
        var result = await repository.CopyAsync(roadmapId, ownerIds[0], context.User, token, ct);
        if (result.Error == RoadmapCopyError.NotFound) return Results.NotFound();
        if (result.Error == RoadmapCopyError.Forbidden) return Results.Forbid();
        var subject = result.Subject!;
        var roadmap = result.Roadmap!;
        var response = new RoadmapCopyResponse(
            new SubjectResponse(subject.Id, subject.Title, "private", subject.Description, true),
            new RoadmapResponse(roadmap.Id, subject.Id, roadmap.Title, roadmap.Description));
        return Results.Created($"/api/roadmaps/{roadmap.Id}", response);
    }

    private static async Task<IResult> CreateTopic(Guid roadmapId, TopicInput request, HttpContext context, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        var denied = await CheckAccess(roadmapId, context, null, true, catalog, ct);
        if (denied is not null) return denied;
        var errors = GraphRequestValidator.Validate(request);
        if (errors.Count > 0) return ValidationProblem(errors);
        var topic = new Topic { Id = Guid.NewGuid(), RoadmapId = roadmapId, Title = request.Title, Description = request.Description, ImportanceWeight = request.ImportanceWeight, PositionX = request.PositionX, PositionY = request.PositionY, Level = request.Level, StudyStatus = StudyStatus.NotStarted };
        if (!await repository.AddTopicAsync(topic, ct)) return Results.NotFound();
        return Results.Created($"/api/topics/{topic.Id}", ToResponse(topic, false));
    }

    private static async Task<IResult> GetTopic(Guid topicId, HttpContext context, [FromHeader(Name = ShareHeader)] string? shareToken, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var topic = await repository.FindTopicAsync(topicId, ct);
        if (topic is null) return Results.NotFound();
        var denied = await CheckAccess(topic.RoadmapId, context, shareToken, false, catalog, ct);
        if (denied is not null) return denied;
        return Results.Ok(await ResponseAsync(topic, repository, ct));
    }

    private static async Task<IResult> UpdateTopic(Guid topicId, TopicInput request, HttpContext context, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        var topic = await repository.FindTopicAsync(topicId, ct);
        if (topic is null) return Results.NotFound();
        var denied = await CheckAccess(topic.RoadmapId, context, null, true, catalog, ct);
        if (denied is not null) return denied;
        var errors = GraphRequestValidator.Validate(request);
        if (errors.Count > 0) return ValidationProblem(errors);
        topic.Title = request.Title;
        topic.Description = request.Description;
        topic.ImportanceWeight = request.ImportanceWeight;
        topic.PositionX = request.PositionX;
        topic.PositionY = request.PositionY;
        topic.Level = request.Level;
        if (!await repository.UpdateTopicAsync(topic, ct)) return Results.NotFound();
        return Results.Ok(await ResponseAsync(topic, repository, ct));
    }

    private static async Task<IResult> UpdateLeafTopicStatus(Guid topicId, TopicStatusInput request, HttpContext context, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        var topic = await repository.FindTopicAsync(topicId, ct);
        if (topic is null) return Results.NotFound();
        var denied = await CheckAccess(topic.RoadmapId, context, null, true, catalog, ct);
        if (denied is not null) return denied;
        var errors = GraphRequestValidator.Validate(request);
        if (errors.Count > 0) return ValidationProblem(errors);
        var status = request.StudyStatus switch
        {
            "not_started" => StudyStatus.NotStarted,
            "in_progress" => StudyStatus.InProgress,
            "completed" => StudyStatus.Completed,
            _ => throw new ArgumentOutOfRangeException(nameof(request))
        };
        var result = await repository.UpdateLeafStatusAsync(topic, status, ct);
        if (result == TopicStatusUpdateResult.NotFound) return Results.NotFound();
        if (result == TopicStatusUpdateResult.HasChildren) return Results.Conflict();
        return Results.Ok(await ResponseAsync(topic, repository, ct));
    }

    private static async Task<IResult> DeleteTopic(Guid topicId, HttpContext context, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        var topic = await repository.FindTopicAsync(topicId, ct);
        if (topic is null) return Results.NotFound();
        var denied = await CheckAccess(topic.RoadmapId, context, null, true, catalog, ct);
        if (denied is not null) return denied;
        return await repository.DeleteTopicAsync(topic, ct) ? Results.NoContent() : Results.Conflict();
    }

    private static async Task<IResult> ListLinks(Guid roadmapId, HttpContext context, [FromHeader(Name = ShareHeader)] string? shareToken, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var denied = await CheckAccess(roadmapId, context, shareToken, false, catalog, ct);
        if (denied is not null) return denied;
        return Results.Ok((await repository.ListLinksAsync(roadmapId, ct)).Select(ToResponse).ToArray());
    }

    private static async Task<IResult> CreateLink(Guid roadmapId, TopicLinkInput request, HttpContext context, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        var denied = await CheckAccess(roadmapId, context, null, true, catalog, ct);
        if (denied is not null) return denied;
        var errors = GraphRequestValidator.Validate(request);
        if (errors.Count > 0) return ValidationProblem(errors);
        var link = new TopicDependency { RoadmapId = roadmapId, PrerequisiteTopicId = request.ParentTopicId, TopicId = request.ChildTopicId };
        var result = await repository.AddLinkAsync(link, ct);
        if (result.Error == TopicHierarchyError.TopicNotFound) return Results.NotFound();
        if (!result.IsValid) return Results.Conflict(new { error = result.Error.ToString() });
        return Results.Created($"/api/roadmaps/{roadmapId}/dependencies/{request.ParentTopicId}/{request.ChildTopicId}", ToResponse(link));
    }

    private static async Task<IResult> DeleteLink(Guid roadmapId, Guid parentTopicId, Guid childTopicId, HttpContext context, IGraphCatalogRepository catalog, IGraphTopicRepository repository, CancellationToken ct)
    {
        var denied = await CheckAccess(roadmapId, context, null, true, catalog, ct);
        if (denied is not null) return denied;
        var link = new TopicDependency { RoadmapId = roadmapId, PrerequisiteTopicId = parentTopicId, TopicId = childTopicId };
        return await repository.DeleteLinkAsync(link, ct) ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<TopicResponse> ResponseAsync(Topic topic, IGraphTopicRepository repository, CancellationToken ct)
    {
        var topics = await repository.ListTopicsAsync(topic.RoadmapId, ct);
        var links = await repository.ListLinksAsync(topic.RoadmapId, ct);
        var completed = new TopicCompletionCalculator().Calculate(topic.RoadmapId, topics, links).CompletedTopics;
        return ToResponse(topic, completed.GetValueOrDefault(topic.Id));
    }

    private static TopicResponse ToResponse(Topic topic, bool completed) => new(topic.Id, topic.RoadmapId, topic.Title, topic.ImportanceWeight,
        topic.StudyStatus switch { StudyStatus.NotStarted => "not_started", StudyStatus.InProgress => "in_progress", StudyStatus.Completed => "completed", _ => throw new ArgumentOutOfRangeException(nameof(topic)) },
        completed, topic.Description, topic.PositionX, topic.PositionY, topic.Level);
    private static TopicLinkResponse ToResponse(TopicDependency link) => new(link.RoadmapId, link.PrerequisiteTopicId, link.TopicId);
    private static IResult ValidationProblem(IReadOnlyDictionary<string, string[]> errors) => Results.ValidationProblem(errors.ToDictionary(x => x.Key, x => x.Value));
}
