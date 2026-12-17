using StudyGraph.Domain.Entities;

namespace StudyGraph.Application.Services.Interfaces;

public interface IFileStorage
{
    Task<FileAsset> UploadAsync(
        Stream stream,
        string objectName,
        string fileName,
        string contentType,
        long size,
        CancellationToken cancellationToken = default);

    Task<Stream> DownloadAsync(
        string objectName,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string objectName,
        CancellationToken cancellationToken = default);
}