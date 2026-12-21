using JobRotator.Api.Config;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace JobRotator.Api.Auth;

public static class ClerkAuth
{
    public const string AuthorizedPartyClaim = "azp";

    /// <summary>
    /// Verifies Clerk session tokens: RS256 only, signed by the keys at the issuer's JWKS, from the
    /// configured issuer, unexpired (5 seconds of clock skew). Settings are read when the first request
    /// needs them, not while services are registered, so tests and the OpenAPI generator can start without them.
    /// </summary>
    public static IServiceCollection AddClerkAuth(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AppOptions>>((jwt, app) =>
            {
                var settings = app.Value;
                var issuer = settings.ClerkIssuer?.TrimEnd('/');
                var allowedParties = AppOptions.ParseOrigins(settings.ClerkAuthorizedParties).Origins;

                jwt.Authority = issuer;
                // Keep claim names as they appear in the token ("sub", "email", "azp").
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = issuer,
                    ValidateIssuer = true,
                    ValidateAudience = false,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    ValidAlgorithms = ["RS256"],
                    ClockSkew = TimeSpan.FromSeconds(5),
                };
                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = ctx =>
                    {
                        // Clerk sets azp to the origin that asked for the token, and every token this API serves comes from
                        // the site in a browser. So it must be there and be one of ours: a token minted for another app on
                        // the same Clerk instance, or without an origin at all, is refused.
                        if (ctx.Principal?.FindFirst(AuthorizedPartyClaim)?.Value is not { } azp || !IsAllowedParty(azp, allowedParties))
                            ctx.Fail("The token was issued to a different site.");
                        return Task.CompletedTask;
                    },
                };
            });

        return services;
    }

    private static bool IsAllowedParty(string azp, IReadOnlyList<string> allowed)
    {
        var parsed = AppOptions.ParseOrigins(azp).Origins;
        return parsed.Count == 1 && allowed.Contains(parsed[0], StringComparer.OrdinalIgnoreCase);
    }
}
