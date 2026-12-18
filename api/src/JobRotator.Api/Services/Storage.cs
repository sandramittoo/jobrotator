using System.Collections.Concurrent;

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
