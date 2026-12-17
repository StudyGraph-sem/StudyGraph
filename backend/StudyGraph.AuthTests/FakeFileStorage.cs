using System.Collections.Concurrent;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;

namespace StudyGraph.AuthTests;

public sealed class FakeFileStorage : IFileStorage
{
    private readonly ConcurrentDictionary<string, byte[]> files = new();

    public Task<FileAsset> UploadAsync(
        Stream stream,
        string objectName,
        string fileName,
        string contentType,
        long size,
        CancellationToken cancellationToken = default)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);

        files[objectName] = memory.ToArray();

        return Task.FromResult(new FileAsset
        {
            Id = Guid.NewGuid(),
            FileName = fileName,
            ContentType = contentType,
            SizeBytes = size,
            StorageKey = objectName,
            CreatedAt = DateTime.UtcNow
        });
    }

    public Task<Stream> DownloadAsync(
        string objectName,
        CancellationToken cancellationToken = default)
    {
        if (!files.TryGetValue(objectName, out var content))
            throw new FileNotFoundException();

        Stream stream = new MemoryStream(content);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(
        string objectName,
        CancellationToken cancellationToken = default)
    {
        files.TryRemove(objectName, out _);
        return Task.CompletedTask;
    }
}