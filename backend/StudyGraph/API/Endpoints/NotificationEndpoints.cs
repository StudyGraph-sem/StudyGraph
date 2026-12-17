using System.ComponentModel.DataAnnotations;
using StudyGraph.Application.DTOs.Requests;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Interfaces;

namespace StudyGraph.API.Endpoints;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications").WithTags("Notifications").RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            if (!Guid.TryParse(context.HttpContext.User.FindFirst("sub")?.Value, out var userId) || userId == Guid.Empty)
                return Results.Unauthorized();
            var users = context.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
            if (await users.GetByIdAsync(userId, context.HttpContext.RequestAborted) is null) return Results.NotFound();
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            try { return await next(context); }
            catch (ValidationException error)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["pagination"] = [error.Message] });
            }
        });
        group.MapGet("/settings", async (HttpContext context, INotificationService service, CancellationToken ct) =>
            Results.Ok(await service.GetSettingsAsync(UserId(context), ct)))
            .Produces<NotificationSettingsResponse>().Produces(401).Produces(404);
        group.MapPut("/settings", async (HttpContext context, UpdateNotificationSettingsRequest request, INotificationService service, CancellationToken ct) =>
            Results.Ok(await service.UpdateSettingsAsync(UserId(context), request.DeadlineRemindersEnabled, ct)))
            .Produces<NotificationSettingsResponse>().ProducesValidationProblem().Produces(401).Produces(404);
        group.MapGet("/", async (HttpContext context, INotificationService service, CancellationToken ct, int page = 1, int pageSize = 20) =>
            Results.Ok(await service.ListAsync(UserId(context), page, pageSize, ct)))
            .Produces<NotificationPageResponse>().ProducesValidationProblem().Produces(401).Produces(404);
        group.MapGet("/unread-count", async (HttpContext context, INotificationService service, CancellationToken ct) =>
            Results.Ok(new UnreadNotificationCountResponse(await service.CountUnreadAsync(UserId(context), ct))))
            .Produces<UnreadNotificationCountResponse>().Produces(401).Produces(404);
        group.MapPatch("/{id:guid}/read", async (Guid id, HttpContext context, INotificationService service, CancellationToken ct) =>
            await service.MarkReadAsync(UserId(context), id, ct) ? Results.NoContent() : Results.NotFound())
            .Produces(204).Produces(401).Produces(404);
        return app;
    }

    private static Guid UserId(HttpContext context) => Guid.Parse(context.User.FindFirst("sub")!.Value);
}
