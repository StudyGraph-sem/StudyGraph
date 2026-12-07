namespace StudyGraph.Infrastructure.Storage;

public sealed class MinioOptions
{
    public required Uri Endpoint { get; set; }
    public required string AccessKey { get; set; }
    public required string SecretKey { get; set; }
    public required string BucketName { get; set; }
    public bool UseSSL { get; set; } = false;
}