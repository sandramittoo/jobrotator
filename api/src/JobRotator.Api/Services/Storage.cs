using System.Collections.Concurrent;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using JobRotator.Api.Config;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Services;

public interface IStorage
{
    Task PutAsync(string key, Stream content, string contentType, CancellationToken ct);
    Task<string> SignedGetUrlAsync(string key, TimeSpan ttl, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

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

    public Task<string> SignedGetUrlAsync(string key, TimeSpan ttl, CancellationToken ct) =>
        Task.FromResult($"memory://{key}?expires={DateTimeOffset.UtcNow.Add(ttl).ToUnixTimeSeconds()}");

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        _files.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}

/// <summary>S3-compatible object storage (Railway buckets, R2, MinIO). Path-style addressing, private objects, short-lived signed reads.</summary>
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

    public Task<string> SignedGetUrlAsync(string key, TimeSpan ttl, CancellationToken ct) =>
        _client.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
            BucketName = _bucket,
            Key = key,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.Add(ttl),
        });

    public Task DeleteAsync(string key, CancellationToken ct) => _client.DeleteObjectAsync(_bucket, key, ct);

    public void Dispose() => _client.Dispose();
}
