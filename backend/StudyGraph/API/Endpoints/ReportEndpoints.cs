using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Services.Interfaces;
namespace StudyGraph.API.Endpoints;

public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api").WithTags("Statistics and reports").RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            if (!Guid.TryParse(context.HttpContext.User.FindFirst("sub")?.Value, out var id) || id == Guid.Empty)
                return Results.Unauthorized();
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        group.MapGet("/statistics", async (HttpContext context, IStatisticsService service, CancellationToken ct) =>
        {
            var result = await service.GetAsync(UserId(context), ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).Produces<StatisticsResponse>().Produces(401).Produces(404);
        group.MapGet("/reports/progress", async (HttpContext context, IReportService service, CancellationToken ct) =>
        {
            var result = await service.GetAsync(UserId(context), ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).Produces<ProgressReportResponse>().Produces(401).Produces(404);
        group.MapGet("/reports/progress/pdf", async (HttpContext context, IReportService reports, IPdfReportService pdf, CancellationToken ct) =>
        {
            var report = await reports.GetAsync(UserId(context), ct);
            if (report is null) return Results.NotFound();
            ct.ThrowIfCancellationRequested();
            return Results.File(pdf.Generate(report), "application/pdf", $"studygraph-report-{report.Statistics.GeneratedAt:yyyyMMdd-HHmmss}.pdf");
        }).Produces(200, contentType: "application/pdf").Produces(401).Produces(404);
        return app;
    }
    private static Guid UserId(HttpContext context) => Guid.Parse(context.User.FindFirst("sub")!.Value);
}
