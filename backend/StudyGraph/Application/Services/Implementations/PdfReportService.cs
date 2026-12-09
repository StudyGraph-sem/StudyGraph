using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;
namespace StudyGraph.Application.Services.Implementations;

public sealed class PdfReportService : IPdfReportService
{
    private static readonly object FontLock = new();
    public byte[] Generate(ProgressReportResponse report)
    {
        ArgumentNullException.ThrowIfNull(report);
        lock (FontLock)
        {
            GlobalFontSettings.FontResolver ??= new ReportFontResolver();
        }
        var document = new Document();
        document.Info.Title = report.Title;
        document.Info.Author = "StudyGraph";
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = "Noto Sans";
        normal.Font.Size = 10;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(6);
        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.8);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.8);
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.8);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.8);
        var heading = section.AddParagraph(report.Title);
        heading.Format.Font.Size = 20;
        heading.Format.Font.Bold = true;
        heading.Format.SpaceAfter = Unit.FromPoint(14);
        section.AddParagraph($"Пользователь: {WrapLongWords(report.User.DisplayName)}");
        section.AddParagraph($"Сформирован: {FormatDate(report.Statistics.GeneratedAt)}");
        section.AddParagraph($"Предмет / роадмап: {WrapLongWords(report.ScopeTitle ?? "данные недоступны")}");
        var learning = report.Statistics.Learning;
        section.AddParagraph("Прогресс обучения").Format.Font.Bold = true;
        section.AddParagraph(learning.Percentage is decimal percentage
            ? $"Прогресс: {percentage.ToString("0.##", CultureInfo.GetCultureInfo("ru-RU"))}%"
            : "Прогресс: недоступен (не 0%)");
        section.AddParagraph(learning.IsAvailable
            ? $"Завершено тем: {learning.CompletedTopics}; незавершённых: {learning.IncompleteTopics}; всего: {learning.TotalTopics}."
            : learning.UnavailableReason ?? "Данные тем недоступны.");
        var statistics = report.Statistics.Tasks;
        foreach (var scope in (learning.Subjects ?? []).Concat(learning.Roadmaps ?? []))
            section.AddParagraph($"{WrapLongWords(scope.Title)}: {scope.Percentage.ToString("0.##", CultureInfo.GetCultureInfo("ru-RU"))}% ({scope.CompletedTopics}/{scope.TotalTopics} тем)");
        section.AddParagraph("Учебные задачи").Format.Font.Bold = true;
        section.AddParagraph(report.TaskScopeDescription);
        section.AddParagraph($"Всего: {statistics.TotalTasks}; завершено: {statistics.CompletedTasks}; незавершено: {statistics.IncompleteTasks}; просрочено: {statistics.OverdueTasks}.");
        if (report.Tasks.Count == 0) section.AddParagraph("Учебных задач пока нет.");
        else
        {
            var table = section.AddTable();
            table.Borders.Width = Unit.FromPoint(0.5);
            table.Format.Font.Size = 9;
            table.TopPadding = Unit.FromPoint(4);
            table.BottomPadding = Unit.FromPoint(4);
            foreach (var width in new[] { 7.4, 3.6, 3.8, 2.6 }) table.AddColumn(Unit.FromCentimeter(width));
            var header = table.AddRow();
            header.HeadingFormat = true;
            header.Format.Font.Bold = true;
            header.Shading.Color = Colors.LightGray;
            var labels = new[] { "Название", "Статус", "Дедлайн (UTC)", "Просрочена" };
            for (var i = 0; i < labels.Length; i++) header.Cells[i].AddParagraph(labels[i]);
            foreach (var task in report.Tasks)
            {
                var row = table.AddRow();
                row.Cells[0].AddParagraph(WrapLongWords(task.Title));
                row.Cells[1].AddParagraph(task.Status switch {
                    StudyTaskStatus.Todo => "Не начата", StudyTaskStatus.InProgress => "В работе", _ => "Завершена" });
                row.Cells[2].AddParagraph(task.DueAt.HasValue ? FormatDate(task.DueAt.Value) : "Не задан");
                row.Cells[3].AddParagraph(task.IsOverdue ? "Да" : "Нет");
            }
        }
        var footer = section.Footers.Primary.AddParagraph("StudyGraph | Страница ");
        footer.AddPageField();
        footer.AddText(" из ");
        footer.AddNumPagesField();
        footer.Format.Alignment = ParagraphAlignment.Center;
        footer.Format.Font.Size = 8;
        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }
    private static string FormatDate(DateTime value) => value.ToString("dd.MM.yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture);
    private static string WrapLongWords(string value) => string.Join(' ', value.Split(' ').Select(word =>
        string.Join("\u200b", Enumerable.Range(0, (word.Length + 23) / 24).Select(index => word.Substring(index * 24, Math.Min(24, word.Length - index * 24))))));
}
