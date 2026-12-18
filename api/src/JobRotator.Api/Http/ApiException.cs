namespace JobRotator.Api.Http;

public sealed class ApiException(int status, string message, IDictionary<string, string>? errors = null) : Exception(message)
{
    public int Status { get; } = status;
    public IDictionary<string, string>? Errors { get; } = errors;

    public static ApiException BadRequest(string message) => new(400, message);

    public static ApiException Validation(IDictionary<string, string> errors, string message = "Please check the highlighted fields.") =>
        new(422, message, errors);

    public static ApiException Unauthorized() => new(401, "Please sign in to continue.");
    public static ApiException NotFound() => new(404, "We could not find that.");
    public static ApiException Conflict(string message) => new(409, message);
    public static ApiException Forbidden() => new(403, "You do not have access to that.");
    public static ApiException TooLarge(string message) => new(413, message);
    public static ApiException Upstream(string message) => new(502, message);
}
