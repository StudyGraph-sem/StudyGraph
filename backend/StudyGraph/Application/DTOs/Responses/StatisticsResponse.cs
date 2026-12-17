namespace StudyGraph.Application.DTOs.Responses;

public sealed record TaskStatisticsResponse(
    int TotalTasks, int CompletedTasks, int IncompleteTasks, int OverdueTasks,
    IReadOnlyList<StudyTaskResponse> UpcomingDeadlines);

public sealed record LearningScopeProgressResponse(
    Guid Id, string Title, int TotalTopics, int CompletedTopics, decimal Percentage);

public sealed record LearningStatisticsResponse(
    bool IsAvailable, string? UnavailableReason,
    int? TotalTopics, int? CompletedTopics, int? IncompleteTopics, decimal? Percentage,
    IReadOnlyList<LearningScopeProgressResponse>? Subjects,
    IReadOnlyList<LearningScopeProgressResponse>? Roadmaps);

public sealed record StatisticsResponse(
    Guid UserId, DateTime GeneratedAt, TaskStatisticsResponse Tasks, LearningStatisticsResponse Learning);
