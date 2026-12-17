namespace StudyGraph.Application.DTOs.Responses;

public sealed record ReportUserResponse(Guid Id, string DisplayName);

public sealed record ProgressReportResponse(
    string Title, ReportUserResponse User, string? ScopeTitle,
    StatisticsResponse Statistics, IReadOnlyList<StudyTaskResponse> Tasks,
    Guid? RoadmapId = null,
    string TaskScopeDescription = "Все личные учебные задачи пользователя. Задачи пока не привязаны к роадмапам.");
