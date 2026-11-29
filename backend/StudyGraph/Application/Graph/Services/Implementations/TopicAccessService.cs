using System.Security.Claims;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Application.Graph.Services.Interfaces;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Application.Graph.Services.Implementations;

public sealed class TopicAccessService(ITopicAccessRepository repository) : ITopicAccessService
{
    public async Task<TopicAccessResult> CheckAsync(
        Guid topicId,
        ClaimsPrincipal? user,
        TopicAccessOperation operation,
        Guid? shareToken,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(operation))
            throw new ArgumentOutOfRangeException(nameof(operation));

        if (topicId == Guid.Empty)
            return TopicAccessResult.NotFound;

        var context = await repository.FindByTopicIdAsync(topicId, cancellationToken);
        if (context is null)
            return TopicAccessResult.NotFound;

        if (context.TopicId != topicId || context.RoadmapId == Guid.Empty ||
            context.SubjectId == Guid.Empty || context.OwnerUserId == Guid.Empty ||
            !Enum.IsDefined(context.Visibility))
            return TopicAccessResult.Denied;

        var allowed = operation == TopicAccessOperation.Modify
            ? SubjectAccessPolicy.CanManage(context.OwnerUserId, user)
            : SubjectAccessPolicy.CanRead(context.OwnerUserId, context.Visibility, context.ShareToken, user, shareToken);
        return allowed ? TopicAccessResult.Allowed : TopicAccessResult.Denied;
    }
}
