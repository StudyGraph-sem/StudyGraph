namespace StudyGraph.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public bool Enabled { get; set; }
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public string VirtualHost { get; set; } = "studygraph";
    public string NamePrefix { get; set; } = "studygraph";
    public int MaxPublishAttempts { get; set; } = 10;
    public int ConsumerAttempts { get; set; } = 3;
    public int RetryDelayMilliseconds { get; set; } = 1000;
    public string Exchange => NamePrefix + ".events";
    public string Queue => NamePrefix + ".topic-completed.v1";
    public string DeadExchange => Exchange + ".dead";
    public string DeadQueue => Queue + ".dead";
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(HostName) || Port is < 1 or > 65535 || string.IsNullOrWhiteSpace(UserName) ||
            string.IsNullOrWhiteSpace(Password) || string.IsNullOrWhiteSpace(VirtualHost) ||
            string.IsNullOrWhiteSpace(NamePrefix) || NamePrefix.Length > 100 ||
            MaxPublishAttempts is < 1 or > 100 || ConsumerAttempts is < 1 or > 10 || RetryDelayMilliseconds is < 1 or > 60000)
            throw new InvalidOperationException("RabbitMq configuration is missing or invalid.");
    }
}
