using System.Security.Claims;
using StudyGraph.Application.Graph.Access;

namespace StudyGraph.Application.Graph.Services.Interfaces;

public interface ITopicAccessService
{
    Task<TopicAccessResult> CheckAsync(
        Guid topicId,
        ClaimsPrincipal? user,
        TopicAccessOperation operation,
        Guid? shareToken,
        CancellationToken cancellationToken);
}
