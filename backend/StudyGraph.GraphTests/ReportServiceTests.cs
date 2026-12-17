using StudyGraph.Application.DTOs.Requests;
using PdfSharp.Pdf.IO;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Mappings;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Application.Services.Implementations;
using StudyGraph.Domain.Entities;
namespace StudyGraph.GraphTests;

public sealed class ReportServiceTests
{
    private readonly Guid userId = Guid.NewGuid();
    private readonly DateTime now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private sealed class EmptyRepository : IReportRepository
    {
        public Task<(ReportUserResponse User, IReadOnlyList<StudyTask> Tasks, IReadOnlyList<LearningRoadmapSnapshot> Learning)?> ReadAsync(Guid userId, CancellationToken cancellationToken, Guid? roadmapId = null) =>
            Task.FromResult<(ReportUserResponse, IReadOnlyList<StudyTask>, IReadOnlyList<LearningRoadmapSnapshot>)?>(null);
    }
    private StudyTaskResponse TaskItem(string title, DateTime? dueAt, StudyTaskStatus status = StudyTaskStatus.Todo) =>
        StudyTaskMapping.ToResponse(new StudyTask {
            Id = Guid.NewGuid(), UserId = userId, Title = title, DueAt = dueAt,
            Status = status, Priority = StudyTaskPriority.Normal, CreatedAt = now, UpdatedAt = now
        }, now);
    [Fact]
    public void CalculatesCountsAndUpcomingDeadlines()
    {
        var service = new StatisticsService(new EmptyRepository(), TimeProvider.System, new ProgressService());
        var tasks = new[] {
            TaskItem("Прошлый срок", now.AddMinutes(-1)),
            TaskItem("Завершено", now.AddDays(-1), StudyTaskStatus.Completed),
            TaskItem("Будущее", now.AddDays(1)), TaskItem("Без срока", null), TaskItem("Граница", now)
        };
        var result = service.Calculate(userId, tasks, now);
        Assert.Equal(5, result.Tasks.TotalTasks);
        Assert.Equal(1, result.Tasks.CompletedTasks);
        Assert.Equal(4, result.Tasks.IncompleteTasks);
        Assert.Equal(1, result.Tasks.OverdueTasks);
        Assert.Equal(new[] { "Граница", "Будущее" }, result.Tasks.UpcomingDeadlines.Select(task => task.Title));
        Assert.Null(result.Learning.Percentage);
    }
    [Fact]
    public async Task MissingUserDoesNotProduceFakeReport()
    {
        var repository = new EmptyRepository();
        var statistics = new StatisticsService(repository, TimeProvider.System, new ProgressService());
        Assert.Null(await statistics.GetAsync(userId, CancellationToken.None));
        Assert.Null(await new ReportService(repository, statistics, TimeProvider.System).GetAsync(userId, CancellationToken.None));
    }
    [Fact]
    public void RejectsForeignTasks()
    {
        var service = new StatisticsService(new EmptyRepository(), TimeProvider.System, new ProgressService());
        Assert.Throws<ArgumentException>(() => service.Calculate(Guid.NewGuid(), [TaskItem("Чужая", null)], now));
    }
    [Fact]
    public void EmptyTasksReturnZeroButLearningRemainsUnavailable()
    {
        var result = new StatisticsService(new EmptyRepository(), TimeProvider.System, new ProgressService()).Calculate(userId, [], now);
        Assert.Equal(0, result.Tasks.TotalTasks);
        Assert.Equal(0, result.Tasks.OverdueTasks);
        Assert.Null(result.Learning.TotalTopics);
        Assert.Null(result.Learning.Percentage);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(120)]
    public void GeneratesReadablePdfIncludingCyrillicAndMultiplePages(int taskCount)
    {
        var tasks = Enumerable.Range(1, taskCount).Select(index => TaskItem($"Тема {index}: подготовить подробный конспект по программированию и повторить материал", now.AddDays(index))).ToArray();
        var statistics = new StatisticsService(new EmptyRepository(), TimeProvider.System, new ProgressService()).Calculate(userId, tasks, now);
        var report = new ProgressReportResponse("Индивидуальный отчёт об обучении", new(userId, "Анна Иванова"), null, statistics, tasks);
        var bytes = new PdfReportService().Generate(report);
        using var stream = new MemoryStream(bytes);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Assert.True(pdf.PageCount > 0);
        if (taskCount == 120) Assert.True(pdf.PageCount > 1);
        var directory = Environment.GetEnvironmentVariable("STUDYGRAPH_PDF_PREVIEW_DIRECTORY");
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, $"report-{taskCount}.pdf"), bytes);
        }
    }
    [Fact]
    public void PdfDisplaysAvailablePercentageWithoutCalculatingIt()
    {
        var statistics = new StatisticsService(new EmptyRepository(), TimeProvider.System, new ProgressService()).Calculate(userId, [], now);
        statistics = statistics with { Learning = new(true, null, 4, 1, 3, 25m, [], []) };
        var report = new ProgressReportResponse("Отчёт о прогрессе", new(userId, "Тестовый пользователь"), "Алгоритмы", statistics, []);
        var bytes = new PdfReportService().Generate(report);
        using var stream = new MemoryStream(bytes);
        Assert.Equal(1, PdfReader.Open(stream, PdfDocumentOpenMode.Import).PageCount);
        var directory = Environment.GetEnvironmentVariable("STUDYGRAPH_PDF_PREVIEW_DIRECTORY");
        if (directory is not null) File.WriteAllBytes(Path.Combine(directory, "report-progress.pdf"), bytes);
    }
}
