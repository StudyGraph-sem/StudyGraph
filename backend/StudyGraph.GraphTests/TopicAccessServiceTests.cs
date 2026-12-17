using System.Security.Claims;
using StudyGraph.Application.Graph.Access;
using StudyGraph.Application.Graph.Repositories.Interfaces;
using StudyGraph.Application.Graph.Services.Implementations;
using StudyGraph.Domain.Entities.Graph;

namespace StudyGraph.GraphTests;

public class TopicAccessServiceTests
{
    private readonly Guid topicId = Guid.NewGuid();
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly Guid otherId = Guid.NewGuid();
    private readonly Guid shareToken = Guid.NewGuid();

    private static ClaimsPrincipal User(Guid id, string role = "User") => new(
        new ClaimsIdentity([new Claim("sub", id.ToString()), new Claim(ClaimTypes.Role, role)], "test"));

    private TopicAccessContext Context(SubjectVisibility visibility) =>
        new(topicId, Guid.NewGuid(), Guid.NewGuid(), ownerId, visibility, shareToken);

    private static Task<TopicAccessResult> Check(
        TopicAccessContext? context,
        Guid topic,
        ClaimsPrincipal? user,
        TopicAccessOperation operation,
        Guid? token = null) =>
        new TopicAccessService(new TestRepository(context)).CheckAsync(topic, user, operation, token, CancellationToken.None);

    [Theory]
    [InlineData(SubjectVisibility.Private)]
    [InlineData(SubjectVisibility.Public)]
    [InlineData(SubjectVisibility.Unlisted)]
    public async Task OwnerCanReadAndModifyAnyVisibility(SubjectVisibility visibility)
    {
        var context = Context(visibility);
        Assert.Equal(TopicAccessResult.Allowed, await Check(context, topicId, User(ownerId), TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Allowed, await Check(context, topicId, User(ownerId), TopicAccessOperation.Modify));
    }

    [Theory]
    [InlineData(SubjectVisibility.Private)]
    [InlineData(SubjectVisibility.Public)]
    [InlineData(SubjectVisibility.Unlisted)]
    public async Task AuthenticatedAdministratorCanReadAndModify(SubjectVisibility visibility)
    {
        var context = Context(visibility);
        var admin = User(otherId, "Admin");
        Assert.Equal(TopicAccessResult.Allowed, await Check(context, topicId, admin, TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Allowed, await Check(context, topicId, admin, TopicAccessOperation.Modify));
    }

    [Fact]
    public async Task PrivateTopicRejectsVisitorsEvenWithToken()
    {
        var context = Context(SubjectVisibility.Private);
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, null, TopicAccessOperation.Read, shareToken));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, User(otherId), TopicAccessOperation.Read, shareToken));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, User(otherId), TopicAccessOperation.Modify, shareToken));
    }

    [Fact]
    public async Task PublicTopicIsReadableButNotEditableByVisitors()
    {
        var context = Context(SubjectVisibility.Public);
        Assert.Equal(TopicAccessResult.Allowed, await Check(context, topicId, null, TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Allowed, await Check(context, topicId, User(otherId), TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, null, TopicAccessOperation.Modify));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, User(otherId), TopicAccessOperation.Modify));
    }

    [Fact]
    public async Task UnlistedTopicRequiresTokenForVisitorsAndTokenDoesNotAllowEditing()
    {
        var context = Context(SubjectVisibility.Unlisted);
        Assert.Equal(TopicAccessResult.Allowed, await Check(context, topicId, null, TopicAccessOperation.Read, shareToken));
        Assert.Equal(TopicAccessResult.Allowed, await Check(context, topicId, User(otherId), TopicAccessOperation.Read, shareToken));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, null, TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, User(otherId), TopicAccessOperation.Read, Guid.NewGuid()));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, User(otherId), TopicAccessOperation.Modify, shareToken));
    }

    [Fact]
    public async Task MissingOrEmptyStoredTokenDoesNotGrantAccess()
    {
        var context = Context(SubjectVisibility.Unlisted);
        Assert.Equal(TopicAccessResult.Denied, await Check(context with { ShareToken = null }, topicId, null, TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Denied, await Check(context with { ShareToken = Guid.Empty }, topicId, null, TopicAccessOperation.Read, Guid.Empty));
    }

    [Fact]
    public async Task UnauthenticatedOrInvalidIdentityCannotImpersonateOwnerOrAdmin()
    {
        var context = Context(SubjectVisibility.Private);
        var unauthenticatedOwner = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", ownerId.ToString())]));
        var unauthenticatedAdmin = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", otherId.ToString()), new Claim(ClaimTypes.Role, "Admin")]));
        var invalidAdmin = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "invalid"), new Claim(ClaimTypes.Role, "Admin")], "test"));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, unauthenticatedOwner, TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, unauthenticatedAdmin, TopicAccessOperation.Modify));
        Assert.Equal(TopicAccessResult.Denied, await Check(context, topicId, invalidAdmin, TopicAccessOperation.Modify));
    }

    [Fact]
    public async Task AdminRoleFromUnauthenticatedIdentityCannotElevateAnotherIdentity()
    {
        var identity = new ClaimsIdentity([new Claim("sub", otherId.ToString())], "test");
        var forged = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")]);
        var principal = new ClaimsPrincipal([identity, forged]);
        Assert.Equal(TopicAccessResult.Denied, await Check(Context(SubjectVisibility.Private), topicId, principal, TopicAccessOperation.Modify));
    }

    [Fact]
    public async Task MissingTopicIsNotFoundEvenForOwner()
    {
        Assert.Equal(TopicAccessResult.NotFound, await Check(null, topicId, User(ownerId), TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.NotFound, await Check(Context(SubjectVisibility.Public), Guid.Empty, null, TopicAccessOperation.Read));
    }

    [Fact]
    public async Task InvalidContextIsDeniedEvenForPublicOrOwner()
    {
        var context = Context(SubjectVisibility.Public);
        Assert.Equal(TopicAccessResult.Denied, await Check(context with { TopicId = Guid.NewGuid() }, topicId, null, TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Denied, await Check(context with { RoadmapId = Guid.Empty }, topicId, null, TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Denied, await Check(context with { SubjectId = Guid.Empty }, topicId, null, TopicAccessOperation.Read));
        Assert.Equal(TopicAccessResult.Denied, await Check(context with { OwnerUserId = Guid.Empty }, topicId, User(ownerId), TopicAccessOperation.Modify));
        Assert.Equal(TopicAccessResult.Denied, await Check(context with { Visibility = (SubjectVisibility)99 }, topicId, User(ownerId), TopicAccessOperation.Read));
    }

    [Fact]
    public async Task PassesTopicIdAndCancellationTokenToRepository()
    {
        var repository = new TestRepository(Context(SubjectVisibility.Public));
        using var cancellation = new CancellationTokenSource();
        var result = await new TopicAccessService(repository).CheckAsync(topicId, null, TopicAccessOperation.Read, null, cancellation.Token);
        Assert.Equal(TopicAccessResult.Allowed, result);
        Assert.Equal(topicId, repository.RequestedTopicId);
        Assert.Equal(cancellation.Token, repository.Token);
    }

    [Fact]
    public async Task InvalidOperationIsRejected()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Check(Context(SubjectVisibility.Public), topicId, null, (TopicAccessOperation)99));
    }

    private sealed class TestRepository(TopicAccessContext? context) : ITopicAccessRepository
    {
        public Guid RequestedTopicId { get; private set; }
        public CancellationToken Token { get; private set; }

        public Task<TopicAccessContext?> FindByTopicIdAsync(Guid topicId, CancellationToken cancellationToken)
        {
            RequestedTopicId = topicId;
            Token = cancellationToken;
            return Task.FromResult(context);
        }
    }
}
