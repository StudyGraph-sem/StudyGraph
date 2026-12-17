namespace StudyGraph.Domain.Entities;

public sealed class FileAsset
{
    public Guid Id { get; set; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public long SizeBytes { get; init; }
    public required string StorageKey { get; init; }
    public DateTime CreatedAt { get; init; }
    public string? Hash { get; init; }
}