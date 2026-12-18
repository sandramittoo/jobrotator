using System.Reflection;

namespace JobRotator.Api.Config;

public static class BuildContext
{
    // The OpenAPI build task launches Program under this entry assembly with no
    // environment variables set, so startup validation and guards must stand down.
    public static bool IsOpenApiGeneration { get; } =
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
}
