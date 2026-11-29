using StudyGraph.Application.DTOs.Responses;
namespace StudyGraph.Application.Mappings;

public static class ProgressReportMapping
{
    public static ProgressReportResponse ToResponse(ReportUserResponse user, IReadOnlyList<StudyTaskResponse> tasks, StatisticsResponse statistics) =>
        new("Индивидуальный отчёт об обучении", user, null, statistics, tasks);
}
