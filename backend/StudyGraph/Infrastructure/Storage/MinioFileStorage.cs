using StudyGraph.Application.Services.Interfaces;
using Minio;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Infrastructure.Storage;

public class MinioFileStorage : IFileStorage
{
    private readonly IMinioClient _client;

    public MinioFileStorage(IMinioClient minio)
    {
        _client = minio;
    }
    public Task<FileAsset> UploadAsync(Stream stream, string objectName, string fileName, string contentType, long size,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    public Task<Stream> DownloadAsync(string objectName, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    public Task DeleteAsync(string objectName, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }
}