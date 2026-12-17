using StudyGraph.Infrastructure.MongoDB;

namespace StudyGraph.GraphTests;

public sealed class MongoDbOptionsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("invalid/database")]
    [InlineData("invalid.database")]
    public void RejectsInvalidDatabaseName(string name)
    {
        Assert.Throws<InvalidOperationException>(() => new MongoDbOptions
        {
            ConnectionString = "mongodb://localhost:27017", DatabaseName = name
        }.Validate());
    }

    [Fact]
    public void RejectsInvalidConnectionWithoutIncludingCredentials()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new MongoDbOptions
        {
            ConnectionString = "invalid-secret-connection"
        }.Validate());
        Assert.DoesNotContain("invalid-secret-connection", error.ToString());
        new MongoDbOptions { ConnectionString = "mongodb://localhost:27017", DatabaseName = "studygraph_history" }.Validate();
    }
}
