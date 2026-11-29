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

        if (CanManage(context.OwnerUserId, user))
            return TopicAccessResult.Allowed;

        if (operation == TopicAccessOperation.Modify)
            return TopicAccessResult.Denied;

        return context.Visibility switch
        {
            SubjectVisibility.Public => TopicAccessResult.Allowed,
            SubjectVisibility.Unlisted when context.ShareToken is { } token && token != Guid.Empty && token == shareToken
                => TopicAccessResult.Allowed,
            _ => TopicAccessResult.Denied
        };
    }

    private static bool CanManage(Guid ownerId, ClaimsPrincipal? user)
    {
        if (user is null) return false;

        foreach (var identity in user.Identities)
        {
            if (!identity.IsAuthenticated ||
                !Guid.TryParse(identity.FindFirst("sub")?.Value, out var userId) || userId == Guid.Empty)
                continue;

            if (userId == ownerId || new ClaimsPrincipal(identity).IsInRole("Admin"))
                return true;
        }

        return false;
    }
}
