using FluentValidation;
using FluentValidation.Results;

namespace JobRotator.Api.Http;

/// <summary>Validates the request body of type <typeparamref name="T"/> with its FluentValidation validator; failures become a 422 envelope.</summary>
public sealed class ValidationFilter<T>(IValidator<T> validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (context.Arguments.OfType<T>().FirstOrDefault() is { } body)
        {
            var result = await validator.ValidateAsync(body, context.HttpContext.RequestAborted);
            if (!result.IsValid) throw ApiException.Validation(FieldErrors(result));
        }
        return await next(context);
    }

    /// <summary>One message per field, keyed the way the JSON body names it (<c>skills[0].title</c>).</summary>
    public static Dictionary<string, string> FieldErrors(ValidationResult result)
    {
        var errors = new Dictionary<string, string>();
        foreach (var failure in result.Errors)
            errors.TryAdd(CamelCase(failure.PropertyName), failure.ErrorMessage);
        return errors;
    }

    private static string CamelCase(string path) => string.Join('.', path.Split('.').Select(segment =>
        segment.Length > 0 ? char.ToLowerInvariant(segment[0]) + segment[1..] : segment));
}

public static class ValidationExtensions
{
    public static RouteHandlerBuilder Validate<T>(this RouteHandlerBuilder route) => route.AddEndpointFilter<ValidationFilter<T>>();

    /// <summary>Registers every <c>AbstractValidator&lt;T&gt;</c> in this assembly.</summary>
    public static IServiceCollection AddValidators(this IServiceCollection services)
    {
        foreach (var type in typeof(ValidationExtensions).Assembly.GetTypes().Where(t => t is { IsAbstract: false, IsClass: true }))
        {
            var validated = type.BaseType is { IsGenericType: true } b && b.GetGenericTypeDefinition() == typeof(AbstractValidator<>)
                ? b.GetGenericArguments()[0]
                : null;
            if (validated is not null) services.AddSingleton(typeof(IValidator<>).MakeGenericType(validated), type);
        }
        return services;
    }
}
