using JobRotator.Api.Domain;
using Microsoft.AspNetCore.Authorization;

namespace JobRotator.Api.Auth;

public static class Policies
{
    public const string Member = "member";
    public const string Employer = "employer";
    public const string Admin = "admin";

    /// <summary>Each policy means: signed in, and an <c>accounts</c> row with exactly that role.</summary>
    public static IServiceCollection AddRolePolicies(this IServiceCollection services)
    {
        services.AddScoped<CurrentUser>();
        services.AddScoped<IAuthorizationHandler, RoleHandler>();
        services.AddAuthorizationBuilder()
            .AddPolicy(Member, p => p.RequireAuthenticatedUser().AddRequirements(new RoleRequirement(Role.Member)))
            .AddPolicy(Employer, p => p.RequireAuthenticatedUser().AddRequirements(new RoleRequirement(Role.Employer)))
            .AddPolicy(Admin, p => p.RequireAuthenticatedUser().AddRequirements(new RoleRequirement(Role.Admin)));
        return services;
    }
}

public sealed record RoleRequirement(Role Role) : IAuthorizationRequirement;

public sealed class RoleHandler(CurrentUser user) : AuthorizationHandler<RoleRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, RoleRequirement requirement)
    {
        // ASP.NET runs this even when the signed-in check has already failed; there is no account to read then.
        if (context.User.Identity?.IsAuthenticated != true) return;
        if (await user.RoleAsync() == requirement.Role) context.Succeed(requirement);
    }
}
