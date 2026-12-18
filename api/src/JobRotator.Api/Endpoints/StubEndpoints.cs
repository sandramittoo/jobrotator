using JobRotator.Api.Auth;
using JobRotator.Api.Http;

namespace JobRotator.Api.Endpoints;

/// <summary>Placeholders that let role policies be exercised before the real routes land (members: Task 8, admin: Task 13).</summary>
public static class StubEndpoints
{
    public static void MapRoleStubs(this RouteGroupBuilder v1)
    {
        v1.MapGet("/me/member", () => Envelope.Ok()).RequireAuthorization(Policies.Member);
        v1.MapGet("/admin/members", () => Envelope.Ok()).RequireAuthorization(Policies.Admin);
    }
}
