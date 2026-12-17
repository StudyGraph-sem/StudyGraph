using MongoDB.Driver;

namespace StudyGraph.Infrastructure.MongoDB;

public sealed class MongoDbOptions
{
    public string ConnectionString { get; set; } = "";
    public string DatabaseName { get; set; } = "studygraph";

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString) || string.IsNullOrWhiteSpace(DatabaseName) || DatabaseName.Length > 63 ||
            DatabaseName.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '_' and not '-'))
            throw new InvalidOperationException("MongoDb connection and database name must be configured.");
        try
        {
            _ = new MongoUrl(ConnectionString);
        }
        catch (Exception error) when (error is MongoConfigurationException or FormatException or ArgumentException)
        {
            throw new InvalidOperationException("MongoDb connection string is invalid.");
        }
    }
}
