using MongoDB.Driver;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Repositories.Interfaces;

namespace StudyGraph.API.Endpoints;

public static class ProgressHistoryEndpoints
{
    public static IEndpointRouteBuilder MapProgressHistoryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/progress/history", async (HttpContext context, IProgressHistoryRepository repository,
            ILoggerFactory loggerFactory, CancellationToken ct, int page = 1, int pageSize = 20) =>
        {
            if (!Guid.TryParse(context.User.FindFirst("sub")?.Value, out var userId) || userId == Guid.Empty)
                return Results.Unauthorized();
            context.Response.Headers.CacheControl = "no-store";
            if (page is < 1 or > 10000 || pageSize is < 1 or > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["pagination"] = ["Page must be between 1 and 10000; pageSize must be between 1 and 100."]
                });
            try
            {
                return Results.Ok(await repository.GetAsync(userId, page, pageSize, ct));
            }
            catch (Exception error) when (error is MongoException or TimeoutException)
            {
                loggerFactory.CreateLogger("ProgressHistory").LogWarning(
                    "Progress history is unavailable ({ErrorType})", error.GetType().Name);
                context.Response.Headers.RetryAfter = "5";
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Progress history is temporarily unavailable.");
            }
        }).RequireAuthorization().WithTags("Progress history")
            .Produces<ProgressHistoryResponse>().ProducesValidationProblem().Produces(401).ProducesProblem(503);
        return app;
    }
}
