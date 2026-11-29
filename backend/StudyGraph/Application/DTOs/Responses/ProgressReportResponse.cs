namespace StudyGraph.Application.DTOs.Responses;

public sealed record ReportUserResponse(Guid Id, string DisplayName);

public sealed record ProgressReportResponse(
    string Title, ReportUserResponse User, string? ScopeTitle,
    StatisticsResponse Statistics, IReadOnlyList<StudyTaskResponse> Tasks);
