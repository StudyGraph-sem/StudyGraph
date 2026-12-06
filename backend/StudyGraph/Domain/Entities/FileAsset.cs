namespace StudyGraph.Domain.Entities;

public sealed class FileAsset
{
    public Guid Id { get; set; }
    public string FileName { get; init; }
    public string ContentType { get; init; }
    public long SizeBytes { get; init; }
    public string StorageKey { get; init; }
    public DateTime CreatedAt { get; init; }
    public string? Hash { get; init; }
}