using StudyGraph.Application.DTOs.Responses;
using StudyGraph.Domain.Entities;
namespace StudyGraph.Application.Mappings;

public static class StudyTaskMapping
{
    public static StudyTaskResponse ToResponse(StudyTask task, DateTime now) => new(
        task.Id, task.UserId, task.Title, task.Description, task.Status, task.Priority,
        task.DueAt, task.CreatedAt, task.UpdatedAt, task.CompletedAt,
        task.DueAt.HasValue && task.DueAt.Value < now && task.Status != StudyTaskStatus.Completed);
}
