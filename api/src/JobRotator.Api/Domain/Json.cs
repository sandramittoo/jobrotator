using System.Text.Json;
using System.Text.Json.Serialization;

namespace JobRotator.Api.Domain;

/// <summary>The one set of JSON rules: camelCase, string enums by wire name, dates as YYYY-MM-DD. The host and the tests both use it.</summary>
public static class Json
{
    public static JsonSerializerOptions Options { get; } = Configure(new JsonSerializerOptions());

    public static JsonSerializerOptions Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DictionaryKeyPolicy = null;
        options.NumberHandling = JsonNumberHandling.Strict; // numbers are numbers, in the API and in the generated types
        // No naming policy on the converter: wire names come from [JsonStringEnumMemberName].
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
