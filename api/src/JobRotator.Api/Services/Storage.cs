using System.Collections.Concurrent;
using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using JobRotator.Api.Config;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Services;

public interface IStorage
{
    Task PutAsync(string key, Stream content, string contentType, CancellationToken ct);
    /// <summary>The file, or null when nothing is stored under that key. The caller disposes the stream.</summary>
    Task<StoredFile?> OpenAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public sealed record StoredFile(Stream Content, string ContentType);

/// <summary>In-memory storage for Development and Testing only.</summary>
public sealed class MemoryStorage : IStorage
{
    private readonly ConcurrentDictionary<string, (byte[] Bytes, string ContentType)> _files = new();

    public int Count => _files.Count;

    public IReadOnlyCollection<string> Keys => [.. _files.Keys];

    public void Clear() => _files.Clear();

    public (byte[] Bytes, string ContentType)? Get(string key) =>
        _files.TryGetValue(key, out var file) ? file : null;

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        _files[key] = (buffer.ToArray(), contentType);
    }

    public Task<StoredFile?> OpenAsync(string key, CancellationToken ct) =>
        Task.FromResult(Get(key) is { } file ? new StoredFile(new MemoryStream(file.Bytes), file.ContentType) : null);

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        _files.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}

/// <summary>S3-compatible object storage (Railway buckets, R2, MinIO). Path-style addressing, private objects, read only through the API.</summary>
public sealed class S3Storage : IStorage, IDisposable
{
    private readonly AmazonS3Client _client;
    private readonly string _bucket;

    public S3Storage(IOptions<AppOptions> options)
    {
        var o = options.Value;
        _bucket = o.S3Bucket ?? throw new InvalidOperationException("S3_BUCKET is not set.");
        _client = new AmazonS3Client(
            new BasicAWSCredentials(o.S3AccessKeyId, o.S3SecretAccessKey),
            new AmazonS3Config
            {
                ServiceURL = o.S3Endpoint,
                ForcePathStyle = true,
                AuthenticationRegion = o.S3Region is { Length: > 0 } region ? region : "auto",
            });
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct) =>
        await _client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket,
            Key = key,
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
        }, ct);

    public async Task<StoredFile?> OpenAsync(string key, CancellationToken ct)
    {
        try
        {
            var file = await _client.GetObjectAsync(_bucket, key, ct);
            return new StoredFile(file.ResponseStream, file.Headers.ContentType);
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Task DeleteAsync(string key, CancellationToken ct) => _client.DeleteObjectAsync(_bucket, key, ct);

    public void Dispose() => _client.Dispose();
}
