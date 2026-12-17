using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.Services.Interfaces;
using System.ComponentModel.DataAnnotations;
using StudyGraph.Application.Repositories.Interfaces;

namespace StudyGraph.API.Endpoints;

public static class CustomFieldEndpoints
{
    public static IEndpointRouteBuilder MapCustomFieldEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/topics/{topicId:guid}/custom-fields")
            .WithTags("Custom Fields");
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
        });
        
        group.MapGet("", async (
                Guid topicId,
                HttpContext context,
                [FromHeader(Name = "X-StudyGraph-Share-Token")] string? shareToken,
                ICustomFieldService service,
                ITopicAccessService accessService,
                CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                var denied = await CheckAccess(
                    topicId, context, shareToken, false, accessService, ct);

                if (denied is not null)
                    return denied;

                return Results.Ok(
                    await service.GetAllDefinitionByTopicIdAsync(topicId, ct));
            })
            .WithName("GetCustomFieldDefinitions");

        group.MapGet("/{id:guid}", async (
                Guid topicId,
                Guid id,
                HttpContext context,
                [FromHeader(Name = "X-StudyGraph-Share-Token")] string? shareToken,
                ICustomFieldService service,
                ITopicAccessService accessService,
                CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                var denied = await CheckAccess(
                    topicId, context, shareToken, false, accessService, ct);

                if (denied is not null)
                    return denied;

                var definition = await service.GetByIdAsync(topicId, id, ct);

                return definition is null
                    ? Results.NotFound()
                    : Results.Ok(definition);
            })
            .WithName("GetCustomFieldDefinitionById");

        
        group.MapPost("", async (
                Guid topicId,
                HttpContext context,
                ITopicAccessService accessService,
                CreateCustomFieldDefinitionRequest request,
                ICustomFieldService service,
                CancellationToken ct) =>
            {
                var denied = await CheckAccess(
                    topicId, context, null, true, accessService, ct);

                if (denied is not null)
                    return denied;

                var definition = await service.CreateAsync(topicId, request, ct);

                return Results.Created(
                    $"/api/topics/{topicId}/custom-fields/{definition.Id}",
                    definition);
            })
            .WithName("CreateCustomFieldDefinition");

        
        group.MapPut("/{id:guid}", async (
                Guid topicId,
                Guid id,
                HttpContext context,
                ITopicAccessService accessService,
                UpdateCustomFieldDefinitionRequest request,
                ICustomFieldService service,
                CancellationToken ct) =>
            {
                var denied = await CheckAccess(
                    topicId, context, null, true, accessService, ct);

                if (denied is not null)
                    return denied;

                var definition = await service.UpdateAsync(topicId, id, request, ct);

                return definition is null
                    ? Results.NotFound()
                    : Results.Ok(definition);
            })
            .WithName("UpdateCustomFieldDefinition");

        
        group.MapDelete("/{id:guid}", async (
                Guid topicId,
                Guid id,
                HttpContext context,
                ITopicAccessService accessService,
                ICustomFieldService service,
                CancellationToken ct) =>
            {
                var denied = await CheckAccess(
                    topicId, context, null, true, accessService, ct);

                if (denied is not null)
                    return denied;

                return await service.DeleteDefinitionAsync(topicId, id, ct)
                    ? Results.NoContent()
                    : Results.NotFound();
            })
            .WithName("DeleteCustomFieldDefinition");
        
        group.MapGet("/notes/{noteId:guid}/values", async (
                Guid topicId,
                Guid noteId,
                HttpContext context,
                [FromHeader(Name = ShareHeader)] string? shareToken,
                ICustomFieldService service,
                INoteRepository noteRepository,
                ITopicAccessService accessService,
                CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                var denied = await CheckAccess(
                    topicId, context, shareToken, false, accessService, ct);

                if (denied is not null)
                    return denied;

                var note = await noteRepository.GetByIdAsync(
                    topicId, noteId, ct);

                if (note is null)
                    return Results.NotFound();

                var values = await service.GetValuesByNoteIdAsync(noteId, ct);

                return Results.Ok(values);
            })
            .WithName("GetCustomFieldValuesByNote");

        
        group.MapPut("/notes/{noteId:guid}/values/{id:guid}", async (
                Guid topicId,
                Guid noteId,
                Guid id,
                HttpContext context,
                ITopicAccessService accessService,
                SetCustomFieldValueRequest request,
                ICustomFieldService service,
                CancellationToken ct) =>
            {
                var denied = await CheckAccess(
                    topicId, context, null, true, accessService, ct);

                if (denied is not null)
                    return denied;

                var value = await service.SetValueAsync(
                    topicId, noteId, id, request, ct);

                return value is null
                    ? Results.NotFound()
                    : Results.Ok(value);
            })
            .WithName("SetCustomFieldValue");

        
        group.MapDelete("/notes/{noteId:guid}/values/{id:guid}", async (
                Guid topicId,
                Guid noteId,
                Guid id,
                HttpContext context,
                ITopicAccessService accessService,
                ICustomFieldService service,
                INoteRepository noteRepository,
                CancellationToken ct) =>
            {
                var denied = await CheckAccess(
                    topicId, context, null, true, accessService, ct);

                if (denied is not null)
                    return denied;
                
                return await service.DeleteValueAsync(topicId, noteId, id, ct)
                    ? Results.NoContent()
                    : Results.NotFound();
            })
            .WithName("DeleteCustomFieldValue");

        
        group.MapGet("/{id:guid}/notes", async (
                Guid topicId,
                Guid id,
                [FromQuery] string value,
                HttpContext context,
                [FromHeader(Name = ShareHeader)] string? shareToken,
                ICustomFieldService service,
                ITopicAccessService accessService,
                CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                var denied = await CheckAccess(
                    topicId, context, shareToken, false, accessService, ct);

                if (denied is not null)
                    return denied;

                var notes = await service.GetNotesByFieldValueAsync(
                    topicId, id, value, ct);

                return Results.Ok(notes);
            })
            .WithName("GetNotesByCustomFieldValue");
        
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