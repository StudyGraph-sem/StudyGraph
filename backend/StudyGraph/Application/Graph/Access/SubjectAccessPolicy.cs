using System.Security.Claims;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.Application.Graph.Access;

public static class SubjectAccessPolicy
{
    public static bool CanManage(Guid ownerId, ClaimsPrincipal? user)
    {
        if (ownerId == Guid.Empty || user is null) return false;

        foreach (var identity in user.Identities)
        {
            if (!TryGetUserId(identity, out var userId)) continue;
            if (userId == ownerId || new ClaimsPrincipal(identity).IsInRole("Admin")) return true;
        }

        return false;
    }

    public static bool CanRead(Guid ownerId, SubjectVisibility visibility, Guid? storedToken, ClaimsPrincipal? user, Guid? shareToken)
    {
        if (ownerId == Guid.Empty || !Enum.IsDefined(visibility)) return false;
        if (CanManage(ownerId, user)) return true;
        return visibility == SubjectVisibility.Public ||
               visibility == SubjectVisibility.Unlisted && storedToken is { } token && token != Guid.Empty && token == shareToken;
    }

    public static Guid[] UserIds(ClaimsPrincipal? user)
    {
        if (user is null) return [];
        return user.Identities.Select(identity => TryGetUserId(identity, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty).Distinct().ToArray();
    }

    public static bool IsAdmin(ClaimsPrincipal? user) => user is not null && user.Identities.Any(identity =>
        TryGetUserId(identity, out _) && new ClaimsPrincipal(identity).IsInRole("Admin"));

    private static bool TryGetUserId(ClaimsIdentity identity, out Guid userId)
    {
        userId = Guid.Empty;
        return identity.IsAuthenticated && Guid.TryParse(identity.FindFirst("sub")?.Value, out userId) && userId != Guid.Empty;
    }
}
