using JobRotator.Api.Services;

namespace JobRotator.Api.Http;

/// <summary>
/// A private file sent by the API itself, so nobody is ever handed an address in the file store.
/// Browsers must not keep it, and must not guess at a type other than the one found when it was uploaded.
/// </summary>
public sealed class PrivateFile(Stream content, string contentType) : IResult
{
    public static async Task<IResult> FromAsync(IStorage storage, string key, CancellationToken ct) =>
        await storage.OpenAsync(key, ct) is { } file ? new PrivateFile(file.Content, file.ContentType) : throw ApiException.NotFound();

    public Task ExecuteAsync(HttpContext http)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Stream(content, contentType).ExecuteAsync(http);
    }
}
