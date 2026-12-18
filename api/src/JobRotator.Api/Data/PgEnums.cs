using JobRotator.Api.Domain;

namespace JobRotator.Api.Data;

/// <summary>Receives each enum with its Postgres type name; one list feeds both the Npgsql data source and the EF model.</summary>
public interface IPgEnumRegistrar
{
    void Add<T>(string pgName) where T : struct, Enum;
}

/// <summary>
/// The Postgres enum types. Labels come from [PgName] on each member and equal the JSON wire names,
/// so the database, the API and the site all spell "fair-chance" and "Sick day" the same way.
/// </summary>
public static class PgEnums
{
    public static void RegisterAll(IPgEnumRegistrar r)
    {
        r.Add<Role>("account_role");
        r.Add<Category>("category");
        r.Add<Location>("location");
        r.Add<PayPeriod>("pay_period");
        r.Add<WorkKind>("work_kind");
        r.Add<Group>("member_group");
        r.Add<CredentialKind>("credential_kind");
        r.Add<Hours>("member_hours");
        r.Add<OpeningHours>("opening_hours");
        r.Add<Workplace>("workplace");
        r.Add<CoverReason>("cover_reason");
        r.Add<MemberStatus>("member_status");
        r.Add<OpeningStatus>("opening_status");
        r.Add<QueueState>("queue_state");
        r.Add<BuyoutStatus>("buyout_status");
        r.Add<MembershipId>("membership_plan");
        r.Add<Origin>("origin");
    }
}
