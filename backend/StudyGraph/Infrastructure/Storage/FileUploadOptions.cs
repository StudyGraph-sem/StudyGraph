namespace StudyGraph.Infrastructure.Storage;

public sealed class FileUploadOptions
{
    public long MaxSizeBytes { get; set; } = 10 * 1024 * 1024;

    public string[] AllowedContentTypes { get; set; } = [];
}