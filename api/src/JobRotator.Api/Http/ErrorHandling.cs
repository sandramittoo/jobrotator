using Microsoft.AspNetCore.Diagnostics;

namespace JobRotator.Api.Http;

public static class ErrorHandling
{
    public const string GenericMessage = "Something went wrong. Please try again.";

    /// <summary>Makes every non-2xx response an envelope, including ones the framework produces itself.</summary>
    public static void UseEnvelopeErrors(this WebApplication app)
    {
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            // A refusal we raised on purpose (404, 409, 422 ...) is an answer, not a fault: keep it out of the error log.
            SuppressDiagnosticsCallback = c => c.Exception is ApiException or BadHttpRequestException,
            ExceptionHandler = Handle,
        });

        // Only fires for empty-bodied error responses (401, 403, 404, 405 ...).
        app.UseStatusCodePages(ctx => Envelope.Fail(ctx.HttpContext.Response.StatusCode,
            MessageFor(ctx.HttpContext.Response.StatusCode)).ExecuteAsync(ctx.HttpContext));
    }

    private static async Task Handle(HttpContext ctx)
    {
        var ex = ctx.Features.Get<IExceptionHandlerFeature>()?.Error;
        IResult result;
        switch (ex)
        {
            case ApiException api:
                result = Envelope.Fail(api.Status, api.Message, api.Errors);
                break;
            case BadHttpRequestException bad:
                result = Envelope.Fail(bad.StatusCode, MessageFor(bad.StatusCode));
                break;
            default:
                ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Unhandled")
                    .LogError(ex, "Unhandled exception on {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
                result = Envelope.Fail(500, GenericMessage);
                break;
        }
        await result.ExecuteAsync(ctx);
    }

    private static string MessageFor(int status) => status switch
    {
        400 => "That request was not valid.",
        401 => "Please sign in to continue.",
        403 => "You do not have access to that.",
        404 => "We could not find that.",
        405 => "That method is not allowed here.",
        413 => "That upload is too large.",
        415 => "That content type is not supported.",
        422 => "Please check the highlighted fields.",
        _ => GenericMessage,
    };
}
