using System.Data;
using StudyGraph.Application.DTOs.Responses;
using Microsoft.EntityFrameworkCore;
using StudyGraph.Application.Repositories.Interfaces;
using StudyGraph.Domain.Entities;
namespace StudyGraph.Infrastructure.Persistence.Repositories.Implementations;

public sealed class ReportRepository(AppDbContext context) : IReportRepository
{
    public async Task<(ReportUserResponse User, IReadOnlyList<StudyTask> Tasks)?> ReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var user = await context.Users.AsNoTracking().Where(x => x.Id == userId)
            .Select(x => new ReportUserResponse(x.Id, x.DisplayName)).SingleOrDefaultAsync(cancellationToken);
        if (user is null) return null;
        var tasks = await context.StudyTasks.AsNoTracking().Where(x => x.UserId == userId)
            .OrderBy(x => x.DueAt == null).ThenBy(x => x.DueAt).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (user, tasks);
    }
}
