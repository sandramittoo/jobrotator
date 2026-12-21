using JobRotator.Api.Domain;

namespace JobRotator.Api.Rotation;

/// <summary>
/// The fixed niches within each field, so a role for a pastry chef only reaches people who do pastry. Port of
/// src/lib/platform/niches.ts: the two lists must stay identical. Admins can add more (the <c>niches</c> table).
/// </summary>
public static class Niches
{
    public static readonly IReadOnlyDictionary<Category, IReadOnlyList<string>> Defaults = new Dictionary<Category, IReadOnlyList<string>>
    {
        [Category.Tech] = ["Help desk", "IT support", "Web developer", "Data analyst", "QA tester", "Network technician"],
        [Category.Finance] = ["Bookkeeper", "Payroll", "Accounts payable", "Bank teller", "Tax preparer"],
        [Category.Culinary] = ["Line cook", "Prep cook", "Pastry", "Dishwasher", "Server", "Barista"],
        [Category.Hospitality] = ["Front desk", "Housekeeping", "Event staff", "Concierge", "Banquet server"],
        [Category.Healthcare] = ["Personal support worker", "Medical receptionist", "Pharmacy assistant", "Dental assistant", "Care aide"],
        [Category.Administrative] = ["Receptionist", "Data entry", "Office assistant", "Scheduler", "Records clerk"],
        [Category.Construction] = ["General labourer", "Carpenter", "Electrician's helper", "Painter", "Flagger"],
        [Category.CustomerService] = ["Call centre", "Cashier", "Retail associate", "Stock and warehouse", "Customer support"],
    };

    /// <summary>
    /// Whether a skill's title counts as the niche. Loose, as certificate names are, so a free-text title written before
    /// niches existed still matches: "Pastry chef" is Pastry, "Line Cook" is Line cook.
    /// </summary>
    public static bool Matches(string title, string niche)
    {
        var have = Key(title);
        var want = Key(niche);
        return have.Length > 2 && want.Length > 2 && (have == want || have.Contains(want, StringComparison.Ordinal) || want.Contains(have, StringComparison.Ordinal));
    }

    internal static string Key(string name) =>
        new(name.ToLowerInvariant().Where(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9')).ToArray());
}
