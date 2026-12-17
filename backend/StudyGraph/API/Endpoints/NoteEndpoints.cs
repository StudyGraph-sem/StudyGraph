using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.Services.Interfaces;
using System.ComponentModel.DataAnnotations;

namespace StudyGraph.API.Endpoints;
public static class NoteEndpoints
{
    public static IEndpointRouteBuilder MapNoteEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/topics/{topicId:guid}/notes")
            .WithTags("Notes");
        group.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (ValidationException error)
            {
                var key = error.ValidationResult?.MemberNames.FirstOrDefault() ?? "request";

                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        [key] = [error.Message]
                    });
            }
        });
        group.MapGet("", async (
                Guid topicId,
                HttpContext context,
                [FromHeader(Name = ShareHeader)] string? shareToken,
                INoteService service,
                ITopicAccessService accessService,
                CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                var denied = await CheckAccess(
                    topicId, context, shareToken, false, accessService, ct);

                if (denied is not null)
                    return denied;

                return Results.Ok(await service.GetByTopicIdAsync(topicId, ct));
            })
            .WithName("GetNotesByTopic");

        group.MapGet("/{noteId:guid}", async (
                Guid topicId,
                Guid noteId,
                HttpContext context,
                [FromHeader(Name = ShareHeader)] string? shareToken,
                INoteService service,
                ITopicAccessService accessService,
                CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                var denied = await CheckAccess(
                    topicId, context, shareToken, false, accessService, ct);
                if (denied is not null)
                    return denied;

                var note = await service.GetByIdAsync(topicId, noteId, ct);

                return note is null ? Results.NotFound() : Results.Ok(note);
            }).WithName("GetNoteById");

        group.MapPost("", async (
                Guid topicId,
                HttpContext context,
                ITopicAccessService accessService,
                CreateNoteRequest request,
                INoteService service,
                CancellationToken ct) =>
            {
                var denied = await CheckAccess(
                    topicId, context, null, true, accessService, ct);

                if (denied is not null)
                    return denied;

                var note = await service.CreateAsync(topicId, request, ct);
                return Results.CreatedAtRoute("GetNoteById", new { topicId = note.TopicId, noteId = note.Id }, note);
            }).WithName("CreateNote");

        group.MapPut("/{noteId:guid}", async (
                Guid topicId,
                Guid noteId,
                HttpContext context,
                ITopicAccessService accessService,
                UpdateNoteRequest request,
                INoteService service,
                CancellationToken ct) =>
            {
                var denied = await CheckAccess(
                    topicId, context, null, true, accessService, ct);

                if (denied is not null)
                    return denied;

                var note = await service.UpdateAsync(topicId, noteId, request, ct);
                return note is null ? Results.NotFound() : Results.Ok(note);
            }).WithName("UpdateNote");

        group.MapDelete("/{noteId:guid}", async (
                Guid topicId,
                Guid noteId,
                HttpContext context,
                ITopicAccessService accessService,
                INoteService service,
                CancellationToken ct) =>
            {
                var denied = await CheckAccess(
                    topicId, context, null, true, accessService, ct);

                if (denied is not null)
                    return denied;

                return await service.DeleteAsync(topicId, noteId, ct)
                    ? Results.NoContent()
                    : Results.NotFound();
            })
            .WithName("DeleteNote");
        return app;
    }

    private const string ShareHeader = "X-StudyGraph-Share-Token";

    private static async Task<IResult?> CheckAccess(
        Guid topicId,
        HttpContext context,
        string? shareToken,
        bool write,
        ITopicAccessService accessService,
        CancellationToken ct)
    {
        Guid? token = null;

        if (shareToken is not null)
        {
            if (!Guid.TryParse(shareToken, out var parsed) || parsed == Guid.Empty)
                return Results.BadRequest();

            token = parsed;
        }

        if (write && SubjectAccessPolicy.UserIds(context.User).Length == 0)
            return Results.Unauthorized();

        var result = await accessService.CheckAsync(
            topicId,
            context.User,
            write ? TopicAccessOperation.Modify : TopicAccessOperation.Read,
            token,
            ct);

        return result switch
        {
            TopicAccessResult.Allowed => null,
            TopicAccessResult.NotFound => Results.NotFound(),
            TopicAccessResult.Denied => Results.Forbid(),
            _ => Results.Forbid()
        };
    }
}