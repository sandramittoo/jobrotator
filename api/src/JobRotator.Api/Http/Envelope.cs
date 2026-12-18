using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Http;

/// <summary>The one response shape: <c>{ ok: true, ... }</c> or <c>{ ok: false, message, errors? }</c>.</summary>
public static class Envelope
{
    public static IResult Ok(object? body = null) => new EnvelopeResult(200, body, null, null);

    public static IResult Created(object body) => new EnvelopeResult(201, body, null, null);

    public static IResult Fail(int status, string message, IDictionary<string, string>? errors = null) =>
        new EnvelopeResult(status, null, message, errors);

    private sealed class EnvelopeResult(int status, object? body, string? message, IDictionary<string, string>? errors) : IResult
    {
        public Task ExecuteAsync(HttpContext http)
        {
            var json = http.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
            var node = new JsonObject { ["ok"] = message is null };

            if (message is not null)
            {
                node["message"] = message;
                if (errors is { Count: > 0 })
                    node["errors"] = JsonSerializer.SerializeToNode(errors, json);
            }
            else if (body is not null)
            {
                if (JsonSerializer.SerializeToNode(body, body.GetType(), json) is not JsonObject props)
                    throw new ArgumentException("Envelope.Ok needs an object body, not a scalar or array.", nameof(body));
                foreach (var (key, value) in props.ToArray())
                {
                    props.Remove(key);
                    node[key] = value;
                }
            }

            http.Response.StatusCode = status;
            return http.Response.WriteAsJsonAsync(node, json);
        }
    }
}
