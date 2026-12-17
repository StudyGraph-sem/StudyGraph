using System.Text.Json;
using StudyGraph.Application.Events;
using StudyGraph.Infrastructure.Messaging;
namespace StudyGraph.GraphTests;

public sealed class TopicCompletedContractTests
{
    [Fact]
    public void CreatesVersionedUtcEventWithoutSecrets()
    {
        var now = DateTimeOffset.Now;
        var message = TopicCompleted.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now);
        Assert.NotEqual(Guid.Empty, message.EventId);
        Assert.Equal(TimeSpan.Zero, message.OccurredAt.Offset);
        Assert.Equal(now.ToUniversalTime(), message.OccurredAt);
        Assert.Equal(1, message.Version);
        var json = JsonSerializer.Serialize(message);
        Assert.DoesNotContain("Password", json);
        Assert.DoesNotContain("Token", json);
        Assert.Equal(message, JsonSerializer.Deserialize<TopicCompleted>(json));
    }
    [Fact]
    public void RejectsMissingIdentifiersAndUnknownVersion()
    {
        var message = TopicCompleted.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);
        foreach (var invalid in new[] { message with { UserId = Guid.Empty }, message with { TopicId = Guid.Empty },
            message with { EventId = Guid.Empty }, message with { RoadmapId = Guid.Empty },
            message with { Version = 2 }, message with { OccurredAt = default } })
            Assert.Throws<ArgumentException>(() => invalid.Validate());
    }
    [Fact]
    public void ValidatesConfigurationWithoutLoggingSecrets()
    {
        Assert.Throws<InvalidOperationException>(() => new RabbitMqOptions().Validate());
        new RabbitMqOptions { UserName = "test", Password = "test-only" }.Validate();
        Assert.Throws<InvalidOperationException>(() => new RabbitMqOptions { UserName = "test", Password = "test-only", ConsumerAttempts = 0 }.Validate());
    }
}
