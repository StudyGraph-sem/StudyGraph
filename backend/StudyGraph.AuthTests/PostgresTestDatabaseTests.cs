using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using StudyGraph.Domain.Entities;
using StudyGraph.Domain.Entities.Graph;
using StudyGraph.Testing;

namespace StudyGraph.AuthTests;

public sealed class PostgresTestDatabaseTests
{
    [Theory]
    [InlineData("studygraph")]
    [InlineData("postgres")]
    [InlineData("studygraph_reports_tests")]
    [InlineData("")]
    public void RefusesConnectionsWithoutExplicitTestDatabase(string name)
    {
        Assert.Throws<InvalidOperationException>(() => new PostgresTestDatabase(
            "reports", new NpgsqlConnectionStringBuilder { Host = "localhost", Database = name }.ConnectionString));
    }

    [Fact]
    public void DoesNotFallBackToApplicationConnection()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=studygraph"
        }).Build();

        Assert.Throws<InvalidOperationException>(() => PostgresTestDatabase.FromConfiguration("reports", configuration));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Reports")]
    [InlineData("reports;DROP DATABASE studygraph")]
    [InlineData("abcdefghijklmn")]
    public void RejectsUnsafeDatabaseNameParts(string purpose)
    {
        Assert.Throws<ArgumentException>(() => new PostgresTestDatabase(purpose,
            "Host=localhost;Database=studygraph_tests"));
    }

    [Fact]
    public async Task ConcurrentDatabasesIsolateEnumsAndReleaseConnections()
    {
        await using var first = PostgresTestDatabase.FromConfiguration("isolation");
        await using var second = PostgresTestDatabase.FromConfiguration("isolation");
        Assert.NotEqual(first.DatabaseName, second.DatabaseName);
        Assert.False(new NpgsqlConnectionStringBuilder(first.ConnectionString).Pooling);
        Assert.Equal("public", new NpgsqlConnectionStringBuilder(first.ConnectionString).SearchPath);
        await Task.WhenAll(first.InitializeAsync(), second.InitializeAsync());

        await Task.WhenAll(SaveSubjectAsync(first, SubjectVisibility.Private),
            SaveSubjectAsync(second, SubjectVisibility.Public));
        await using (var context = first.CreateContext())
            Assert.Equal(SubjectVisibility.Private, (await context.Subjects.SingleAsync()).Visibility);
        await using (var context = second.CreateContext())
            Assert.Equal(SubjectVisibility.Public, (await context.Subjects.SingleAsync()).Visibility);

        var inspection = new NpgsqlConnectionStringBuilder(first.ConnectionString) { Database = "postgres" };
        await first.DisposeAsync();
        await second.DisposeAsync();
        await using var connection = new NpgsqlConnection(inspection.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_database WHERE datname = @first OR datname = @second", connection);
        command.Parameters.AddWithValue("first", first.DatabaseName);
        command.Parameters.AddWithValue("second", second.DatabaseName);
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync())!);
    }

    private static async Task SaveSubjectAsync(PostgresTestDatabase database, SubjectVisibility visibility)
    {
        await using var context = database.CreateContext();
        var userId = Guid.NewGuid();
        context.Users.Add(new User
        {
            Id = userId,
            Email = userId + "@example.com",
            DisplayName = "Test owner",
            PasswordHash = "unused",
            Role = "User",
            CreatedAt = DateTime.UtcNow
        });
        context.Subjects.Add(new Subject
        {
            Id = Guid.NewGuid(), OwnerUserId = userId, Title = "Test subject", Visibility = visibility
        });
        await context.SaveChangesAsync();
    }
}
