using JobRotator.Api.Config;
using JobRotator.Api.Domain;
using JobRotator.Api.Endpoints;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace JobRotator.Api.Http;

/// <summary>
/// Puts every domain type in the OpenAPI document as a named schema, so the site's generated
/// types include them before any endpoint returns them. Endpoints add their own types as they appear.
/// </summary>
public static class OpenApiSetup
{
    private const string CatalogPath = "/v1/_domain-types";

    public static IServiceCollection AddApiDocument(this IServiceCollection services) =>
        services.AddOpenApi(o =>
        {
            o.CreateSchemaReferenceId = t =>
                t.Type.Namespace == typeof(Role).Namespace ? t.Type.Name : OpenApiOptions.CreateDefaultSchemaReferenceId(t);
            o.AddSchemaTransformer((schema, context, _) =>
            {
                if (context.JsonTypeInfo.Type.IsEnum) schema.Type = JsonSchemaType.String;
                // A placement with no opening sends null (see NoOpeningConverter).
                if (context.JsonTypeInfo.Type == typeof(Placement) && schema.Properties is { } props && props.TryGetValue("openingId", out var prop) && prop is OpenApiSchema opening)
                    opening.Type = JsonSchemaType.String | JsonSchemaType.Null;
                // The headcount is read as text from a string or a number (see TextOrNumberConverter), and described as text.
                if (context.JsonTypeInfo.Type == typeof(TalentInput) && schema.Properties is { } talent && talent.TryGetValue("headcount", out var headcount) && headcount is OpenApiSchema count)
                    count.Type = JsonSchemaType.String | JsonSchemaType.Null;
                return Task.CompletedTask;
            });
            // The catalog route exists only while the document is generated; once its schemas are
            // in components it is dropped, so it is not in the site's types or in the running API.
            o.AddDocumentTransformer((document, _, _) =>
            {
                document.Paths.Remove(CatalogPath);
                document.Components?.Schemas?.Remove(nameof(DomainCatalog));
                return Task.CompletedTask;
            });
        });

    /// <summary>Maps the generation-only route that makes the generator register the domain types.</summary>
    public static void MapDomainCatalogForDocument(this WebApplication app)
    {
        if (!BuildContext.IsOpenApiGeneration) return;
        app.MapGet(CatalogPath, () => (DomainCatalog?)null);
    }
}

/// <summary>One property per domain type; exists only so the OpenAPI generator walks them all.</summary>
public record DomainCatalog(
    Role Role, Category Category, Location Location, PayPeriod PayPeriod, WorkKind WorkKind, Group Group,
    CredentialKind CredentialKind, Hours Hours, OpeningHours OpeningHours, Workplace Workplace,
    CoverReason CoverReason, MemberStatus MemberStatus, OpeningStatus OpeningStatus, QueueState QueueState,
    BuyoutStatus BuyoutStatus, MembershipId MembershipId, Origin Origin,
    Skill Skill, ProofMeta ProofMeta, Credential Credential, Placement Placement, Member Member,
    Employer Employer, Pay Pay, QueueEntry QueueEntry, Opening Opening, Buyout Buyout,
    LineEntry LineEntry, AdminLineEntry AdminLineEntry, EmployerActivity EmployerActivity, PlacedPerson PlacedPerson,
    JobType JobType, JobListing JobListing);
