using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using StudyGraph.Infrastructure.Persistence;

namespace StudyGraph.Testing;

public sealed class PostgresTestDatabase : IAsyncDisposable
{
    private const string DatabasePrefix = "studygraph_test_";
    private readonly string instanceId = Guid.NewGuid().ToString("N");
    private readonly string adminConnectionString;
    private bool created;

    public string DatabaseName { get; }
    public string ConnectionString { get; }

    public PostgresTestDatabase(string purpose, string sourceConnectionString)
    {
        if (string.IsNullOrWhiteSpace(purpose) || purpose.Length > 13 ||
            !purpose.All(char.IsAsciiLetterLower))
            throw new ArgumentException("Use a test purpose of 1 to 13 lowercase ASCII letters.", nameof(purpose));

        var settings = new NpgsqlConnectionStringBuilder(sourceConnectionString);
        if (settings.Database != "studygraph_tests" || string.IsNullOrWhiteSpace(settings.Host))
            throw new InvalidOperationException("The test connection must explicitly target studygraph_tests.");

        DatabaseName = DatabasePrefix + purpose + "_" + instanceId;
        settings.Pooling = false;
        settings.SearchPath = "public";
        settings.ApplicationName = "StudyGraph integration tests";
        settings.Database = "postgres";
        adminConnectionString = settings.ConnectionString;
        settings.Database = DatabaseName;
        ConnectionString = settings.ConnectionString;
    }

    public static PostgresTestDatabase FromConfiguration(string purpose, IConfiguration? configuration = null)
    {
        configuration ??= new ConfigurationBuilder().AddUserSecrets<Program>().AddEnvironmentVariables().Build();
        var connectionString = configuration["STUDYGRAPH_TEST_CONNECTION"]
            ?? configuration.GetConnectionString("TestConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set STUDYGRAPH_TEST_CONNECTION or ConnectionStrings:TestConnection to studygraph_tests.");
        return new(purpose, connectionString);
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (created) throw new InvalidOperationException("The test database has already been created.");
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{DatabaseName}\"", connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
        created = true;
        try
        {
            await using var context = CreateContext();
            await context.Database.MigrateAsync(cancellationToken);
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    public void ConfigureHost(IWebHostBuilder host)
    {
        host.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        host.UseSetting("RabbitMq:Enabled", "false");
        host.UseSetting("Notifications:WorkerEnabled", "false");
    }

    public async ValueTask DisposeAsync()
    {
        if (!created) return;
        if (!DatabaseName.StartsWith(DatabasePrefix, StringComparison.Ordinal) ||
            !DatabaseName.EndsWith("_" + instanceId, StringComparison.Ordinal) ||
            new NpgsqlConnectionStringBuilder(ConnectionString).Database != DatabaseName)
            throw new InvalidOperationException("Only the database created by this test can be removed.");

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(timeout.Token);
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{DatabaseName}\"", connection);
        await command.ExecuteNonQueryAsync(timeout.Token);
        created = false;
    }
}
