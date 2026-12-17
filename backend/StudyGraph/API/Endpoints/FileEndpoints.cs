
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.Services.Interfaces;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Infrastructure.Storage;

namespace StudyGraph.API.Endpoints;

public static class FileEndpoints
{
    private const string ShareHeader = "X-StudyGraph-Share-Token";

    public static IEndpointRouteBuilder MapFileEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(
                "/api/topics/{topicId:guid}/notes/{noteId:guid}/files")
            .WithTags("Files");

        group.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (ValidationException error)
            {
                var key = error.ValidationResult?.MemberNames.FirstOrDefault()
                          ?? "request";

                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        [key] = [error.Message]
                    });
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (ArgumentException error)
            {
                return Results.BadRequest(error.Message);
            }
        });

        group.MapPost("", async (
            Guid topicId,
            Guid noteId,
            HttpContext context,
            ITopicAccessService accessService,
            IFormFile file,
            IFileService service,
            IOptions<FileUploadOptions> uploadOptions,
            CancellationToken ct) =>
        {
            var denied = await CheckAccess(
                topicId, context, null, true, accessService, ct);

            if (denied is not null)
                return denied;

            if (file.Length == 0)
                return Results.BadRequest("File is empty.");

            if (file.Length > uploadOptions.Value.MaxSizeBytes)
                return Results.BadRequest("File is too large.");
            await using var stream = file.OpenReadStream();

            var request = new UploadFileRequest(
                stream,
                file.FileName,
                file.ContentType,
                file.Length);

            var result = await service.UploadAsync(
                topicId, noteId, request, ct);

            return Results.Created(
                $"/api/topics/{topicId}/notes/{noteId}/files/{result.Id}",
                result);
        })
        .WithName("UploadNoteFile")
        .DisableAntiforgery();

        group.MapGet("", async (
            Guid topicId,
            Guid noteId,
            HttpContext context,
            [FromHeader(Name = ShareHeader)] string? shareToken,
            ITopicAccessService accessService,
            IFileService service,
            CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";

            var denied = await CheckAccess(
                topicId, context, shareToken, false, accessService, ct);

            if (denied is not null)
                return denied;

            return Results.Ok(
                await service.GetByNoteIdAsync(topicId, noteId, ct));
        })
        .WithName("GetNoteFiles");

        group.MapGet("/{fileId:guid}", async (
            Guid topicId,
            Guid noteId,
            Guid fileId,
            HttpContext context,
            [FromHeader(Name = ShareHeader)] string? shareToken,
            ITopicAccessService accessService,
            IFileService service,
            CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";

            var denied = await CheckAccess(
                topicId, context, shareToken, false, accessService, ct);

            if (denied is not null)
                return denied;

            var result = await service.DownloadAsync(
                topicId, noteId, fileId, ct);

            if (result is null)
                return Results.NotFound();

            return Results.File(
                result.Value.Content,
                result.Value.File.ContentType,
                result.Value.File.FileName);
        })
        .WithName("DownloadNoteFile");

        group.MapDelete("/{fileId:guid}", async (
            Guid topicId,
            Guid noteId,
            Guid fileId,
            HttpContext context,
            ITopicAccessService accessService,
            IFileService service,
            CancellationToken ct) =>
        {
            var denied = await CheckAccess(
                topicId, context, null, true, accessService, ct);

            if (denied is not null)
                return denied;

            await service.DeleteAsync(topicId, noteId, fileId, ct);

            return Results.NoContent();
        })
        .WithName("DeleteNoteFile");

        return app;
    }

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
            if (!Guid.TryParse(shareToken, out var parsed) ||
                parsed == Guid.Empty)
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
