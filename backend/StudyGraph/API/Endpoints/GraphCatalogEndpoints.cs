using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.DTOs.Requests;
using StudyGraph.Application.Graph.DTOs.Responses;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Application.Graph.Validation;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.API.Endpoints;

public static class GraphCatalogEndpoints
{
    private const string ShareHeader = "X-StudyGraph-Share-Token";

    public static IEndpointRouteBuilder MapGraphCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var subjects = app.MapGroup("/api/subjects").WithTags("Subjects");
        subjects.MapGet("", ListSubjects).WithName("ListSubjects").Produces<SubjectResponse[]>();
        subjects.MapPost("", CreateSubject).RequireAuthorization().WithName("CreateSubject")
            .Produces<SubjectResponse>(201).ProducesValidationProblem().Produces(401);
        subjects.MapGet("/{subjectId:guid}", GetSubject).WithName("GetSubject")
            .Produces<SubjectResponse>().Produces(400).Produces(403).Produces(404);
        subjects.MapPut("/{subjectId:guid}", UpdateSubject).RequireAuthorization().WithName("UpdateSubject")
            .Produces<SubjectResponse>().ProducesValidationProblem().Produces(401).Produces(403).Produces(404);
        subjects.MapDelete("/{subjectId:guid}", DeleteSubject).RequireAuthorization().WithName("DeleteSubject")
            .Produces(204).Produces(401).Produces(403).Produces(404).Produces(409);
        subjects.MapGet("/{subjectId:guid}/share-link", GetShareLink).RequireAuthorization().WithName("GetSubjectShareLink")
            .Produces<ShareLinkResponse>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(500);
        subjects.MapGet("/{subjectId:guid}/roadmaps", ListRoadmaps).WithName("ListRoadmaps")
            .Produces<RoadmapResponse[]>().Produces(400).Produces(403).Produces(404);
        subjects.MapPost("/{subjectId:guid}/roadmaps", CreateRoadmap).RequireAuthorization().WithName("CreateRoadmap")
            .Produces<RoadmapResponse>(201).ProducesValidationProblem().Produces(401).Produces(403).Produces(404);

        var roadmaps = app.MapGroup("/api/roadmaps").WithTags("Roadmaps");
        roadmaps.MapGet("/{roadmapId:guid}", GetRoadmap).WithName("GetRoadmap")
            .Produces<RoadmapResponse>().Produces(400).Produces(403).Produces(404);
        roadmaps.MapPut("/{roadmapId:guid}", UpdateRoadmap).RequireAuthorization().WithName("UpdateRoadmap")
            .Produces<RoadmapResponse>().ProducesValidationProblem().Produces(401).Produces(403).Produces(404);
        roadmaps.MapDelete("/{roadmapId:guid}", DeleteRoadmap).RequireAuthorization().WithName("DeleteRoadmap")
            .Produces(204).Produces(401).Produces(403).Produces(404).Produces(409);
        return app;
    }

    private static async Task<IResult> ListSubjects(HttpContext context, IGraphCatalogRepository repository, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var subjects = await repository.ListSubjectsAsync(SubjectAccessPolicy.UserIds(context.User), SubjectAccessPolicy.IsAdmin(context.User), ct);
        return Results.Ok(subjects.Select(subject => ToResponse(subject, context.User)).ToArray());
    }

    private static async Task<IResult> CreateSubject(ClaimsPrincipal user, SubjectInput request, IGraphCatalogRepository repository, CancellationToken ct)
    {
        var userIds = SubjectAccessPolicy.UserIds(user);
        if (userIds.Length != 1) return Results.Unauthorized();
        var errors = GraphRequestValidator.Validate(request);
        if (errors.Count > 0) return ValidationProblem(errors);

        var visibility = ParseVisibility(request.Visibility);
        var subject = new Subject
        {
            Id = Guid.NewGuid(), OwnerUserId = userIds[0], Title = request.Title,
            Description = request.Description, Visibility = visibility,
            ShareToken = visibility == SubjectVisibility.Unlisted ? Guid.NewGuid() : null
        };
        if (!await repository.AddSubjectAsync(subject, ct)) return Results.Unauthorized();
        return Results.Created($"/api/subjects/{subject.Id}", ToResponse(subject, user));
    }

    private static async Task<IResult> GetSubject(Guid subjectId, HttpContext context, [FromHeader(Name = ShareHeader)] string? shareToken, IGraphCatalogRepository repository, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!TryShareToken(shareToken, out var token)) return Results.BadRequest();
        var subject = await repository.FindSubjectAsync(subjectId, ct);
        if (subject is null) return Results.NotFound();
        if (!CanRead(subject, context.User, token)) return Results.Forbid();
        return Results.Ok(ToResponse(subject, context.User));
    }

    private static async Task<IResult> UpdateSubject(Guid subjectId, ClaimsPrincipal user, SubjectInput request, IGraphCatalogRepository repository, CancellationToken ct)
    {
        if (SubjectAccessPolicy.UserIds(user).Length == 0) return Results.Unauthorized();
        var subject = await repository.FindSubjectAsync(subjectId, ct);
        if (subject is null) return Results.NotFound();
        if (!SubjectAccessPolicy.CanManage(subject.OwnerUserId, user)) return Results.Forbid();
        var errors = GraphRequestValidator.Validate(request);
        if (errors.Count > 0) return ValidationProblem(errors);

        var visibility = ParseVisibility(request.Visibility);
        subject.Title = request.Title;
        subject.Description = request.Description;
        if (visibility == SubjectVisibility.Unlisted)
        {
            if (subject.Visibility != SubjectVisibility.Unlisted || subject.ShareToken is null || subject.ShareToken == Guid.Empty)
                subject.ShareToken = Guid.NewGuid();
        }
        else subject.ShareToken = null;
        subject.Visibility = visibility;
        try { await repository.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.NotFound(); }
        return Results.Ok(ToResponse(subject, user));
    }

    private static async Task<IResult> DeleteSubject(Guid subjectId, ClaimsPrincipal user, IGraphCatalogRepository repository, CancellationToken ct)
    {
        if (SubjectAccessPolicy.UserIds(user).Length == 0) return Results.Unauthorized();
        var subject = await repository.FindSubjectAsync(subjectId, ct);
        if (subject is null) return Results.NotFound();
        if (!SubjectAccessPolicy.CanManage(subject.OwnerUserId, user)) return Results.Forbid();
        return await repository.DeleteSubjectAsync(subject, ct) ? Results.NoContent() : Results.Conflict();
    }

    private static async Task<IResult> GetShareLink(Guid subjectId, ClaimsPrincipal user, HttpContext context, IConfiguration configuration, IGraphCatalogRepository repository, CancellationToken ct)
    {
        if (SubjectAccessPolicy.UserIds(user).Length == 0) return Results.Unauthorized();
        var subject = await repository.FindSubjectAsync(subjectId, ct);
        if (subject is null) return Results.NotFound();
        if (!SubjectAccessPolicy.CanManage(subject.OwnerUserId, user)) return Results.Forbid();
        if (subject.Visibility != SubjectVisibility.Unlisted || subject.ShareToken is null || subject.ShareToken == Guid.Empty)
            return Results.Conflict();

        var origin = configuration["Frontend:Origin"] ?? "http://localhost:5173";
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return Results.Problem(statusCode: StatusCodes.Status500InternalServerError);
        context.Response.Headers.CacheControl = "no-store";
        var shareUrl = $"{uri.GetLeftPart(UriPartial.Authority)}/subjects/{subject.Id}#shareToken={subject.ShareToken.Value}";
        return Results.Ok(new ShareLinkResponse(shareUrl));
    }

    private static async Task<IResult> ListRoadmaps(Guid subjectId, HttpContext context, [FromHeader(Name = ShareHeader)] string? shareToken, IGraphCatalogRepository repository, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!TryShareToken(shareToken, out var token)) return Results.BadRequest();
        var subject = await repository.FindSubjectAsync(subjectId, ct);
        if (subject is null) return Results.NotFound();
        if (!CanRead(subject, context.User, token)) return Results.Forbid();
        var roadmaps = await repository.ListRoadmapsAsync(subjectId, ct);
        return Results.Ok(roadmaps.Select(ToResponse).ToArray());
    }

    private static async Task<IResult> CreateRoadmap(Guid subjectId, ClaimsPrincipal user, RoadmapInput request, IGraphCatalogRepository repository, CancellationToken ct)
    {
        if (SubjectAccessPolicy.UserIds(user).Length == 0) return Results.Unauthorized();
        var subject = await repository.FindSubjectAsync(subjectId, ct);
        if (subject is null) return Results.NotFound();
        if (!SubjectAccessPolicy.CanManage(subject.OwnerUserId, user)) return Results.Forbid();
        var errors = GraphRequestValidator.Validate(request);
        if (errors.Count > 0) return ValidationProblem(errors);
        var roadmap = new Roadmap { Id = Guid.NewGuid(), SubjectId = subject.Id, Title = request.Title, Description = request.Description };
        if (!await repository.AddRoadmapAsync(roadmap, ct)) return Results.NotFound();
        return Results.Created($"/api/roadmaps/{roadmap.Id}", ToResponse(roadmap));
    }

    private static async Task<IResult> GetRoadmap(Guid roadmapId, HttpContext context, [FromHeader(Name = ShareHeader)] string? shareToken, IGraphCatalogRepository repository, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!TryShareToken(shareToken, out var token)) return Results.BadRequest();
        var roadmap = await repository.FindRoadmapAsync(roadmapId, ct);
        if (roadmap is null) return Results.NotFound();
        var subject = await repository.FindSubjectAsync(roadmap.SubjectId, ct);
        if (subject is null) return Results.NotFound();
        if (!CanRead(subject, context.User, token)) return Results.Forbid();
        return Results.Ok(ToResponse(roadmap));
    }

    private static async Task<IResult> UpdateRoadmap(Guid roadmapId, ClaimsPrincipal user, RoadmapInput request, IGraphCatalogRepository repository, CancellationToken ct)
    {
        if (SubjectAccessPolicy.UserIds(user).Length == 0) return Results.Unauthorized();
        var roadmap = await repository.FindRoadmapAsync(roadmapId, ct);
        if (roadmap is null) return Results.NotFound();
        var subject = await repository.FindSubjectAsync(roadmap.SubjectId, ct);
        if (subject is null) return Results.NotFound();
        if (!SubjectAccessPolicy.CanManage(subject.OwnerUserId, user)) return Results.Forbid();
        var errors = GraphRequestValidator.Validate(request);
        if (errors.Count > 0) return ValidationProblem(errors);
        roadmap.Title = request.Title;
        roadmap.Description = request.Description;
        try { await repository.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.NotFound(); }
        return Results.Ok(ToResponse(roadmap));
    }

    private static async Task<IResult> DeleteRoadmap(Guid roadmapId, ClaimsPrincipal user, IGraphCatalogRepository repository, CancellationToken ct)
    {
        if (SubjectAccessPolicy.UserIds(user).Length == 0) return Results.Unauthorized();
        var roadmap = await repository.FindRoadmapAsync(roadmapId, ct);
        if (roadmap is null) return Results.NotFound();
        var subject = await repository.FindSubjectAsync(roadmap.SubjectId, ct);
        if (subject is null) return Results.NotFound();
        if (!SubjectAccessPolicy.CanManage(subject.OwnerUserId, user)) return Results.Forbid();
        return await repository.DeleteRoadmapAsync(roadmap, ct) ? Results.NoContent() : Results.Conflict();
    }

    private static bool TryShareToken(string? value, out Guid? token)
    {
        token = null;
        if (value is null) return true;
        if (!Guid.TryParse(value, out var parsed) || parsed == Guid.Empty) return false;
        token = parsed;
        return true;
    }

    private static bool CanRead(Subject subject, ClaimsPrincipal user, Guid? token) =>
        SubjectAccessPolicy.CanRead(subject.OwnerUserId, subject.Visibility, subject.ShareToken, user, token);

    private static IResult ValidationProblem(IReadOnlyDictionary<string, string[]> errors) =>
        Results.ValidationProblem(errors.ToDictionary(error => error.Key, error => error.Value));

    private static SubjectVisibility ParseVisibility(string visibility) => visibility switch
    {
        "private" => SubjectVisibility.Private,
        "public" => SubjectVisibility.Public,
        "unlisted" => SubjectVisibility.Unlisted,
        _ => throw new ArgumentOutOfRangeException(nameof(visibility))
    };

    private static SubjectResponse ToResponse(Subject subject, ClaimsPrincipal user) => new(
        subject.Id, subject.Title, subject.Visibility switch
        {
            SubjectVisibility.Private => "private",
            SubjectVisibility.Public => "public",
            SubjectVisibility.Unlisted => "unlisted",
            _ => throw new ArgumentOutOfRangeException(nameof(subject))
        }, subject.Description, SubjectAccessPolicy.CanManage(subject.OwnerUserId, user));

    private static RoadmapResponse ToResponse(Roadmap roadmap) =>
        new(roadmap.Id, roadmap.SubjectId, roadmap.Title, roadmap.Description);
}
