using Minio;
using Minio.DataModel.Args;
using StudyGraph.Application.Services.Interfaces;
using StudyGraph.Domain.Entities;

namespace StudyGraph.Infrastructure.Storage;

public sealed class MinioFileStorage : IFileStorage
{
    private readonly IMinioClient _client;
    private readonly string _bucketName;

    public MinioFileStorage(IMinioClient client, Microsoft.Extensions.Options.IOptions<MinioOptions> options)
    {
        _client = client;
        _bucketName = options.Value.BucketName;
    }

    public async Task<FileAsset> UploadAsync(
        Stream stream,
        string objectName,
        string fileName,
        string contentType,
        long size,
        CancellationToken cancellationToken = default)
    {
        var bucketExists = await _client.BucketExistsAsync(
            new BucketExistsArgs().WithBucket(_bucketName),
            cancellationToken);

        if (!bucketExists)
        {
            await _client.MakeBucketAsync(
                new MakeBucketArgs().WithBucket(_bucketName),
                cancellationToken);
        }

        await _client.PutObjectAsync(
            new PutObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectName)
                .WithStreamData(stream)
                .WithObjectSize(size)
                .WithContentType(contentType),
            cancellationToken);

        return new FileAsset
        {
            Id = Guid.NewGuid(),
            FileName = fileName,
            ContentType = contentType,
            SizeBytes = size,
            StorageKey = objectName,
            CreatedAt = DateTime.UtcNow
        };
    }

    public async Task<Stream> DownloadAsync(
        string objectName,
        CancellationToken cancellationToken = default)
    {
        var memoryStream = new MemoryStream();

        await _client.GetObjectAsync(
            new GetObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectName)
                .WithCallbackStream(stream => stream.CopyTo(memoryStream)),
            cancellationToken);

        memoryStream.Position = 0;
        return memoryStream;
    }

    public async Task DeleteAsync(
        string objectName,
        CancellationToken cancellationToken = default)
    {
        await _client.RemoveObjectAsync(
            new RemoveObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(objectName),
            cancellationToken);
    }
}