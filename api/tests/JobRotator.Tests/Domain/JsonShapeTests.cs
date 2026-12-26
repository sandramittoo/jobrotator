using System.Text.Json;
using JobRotator.Api.Domain;
using Xunit;

namespace JobRotator.Tests.Domain;

public class JsonShapeTests
{
    private static string Ser<T>(T value) => JsonSerializer.Serialize(value, Json.Options);

    [Fact]
    public void Enums_serialise_like_the_site()
    {
        Assert.Equal("\"fair-chance\"", Ser(Group.FairChance));
        Assert.Equal("\"On-site\"", Ser(Workplace.OnSite));
        Assert.Equal("\"Customer Service\"", Ser(Category.CustomerService));
        Assert.Equal("\"Kitchener-Waterloo\"", Ser(Location.KitchenerWaterloo));
        Assert.Equal("\"Sick day\"", Ser(CoverReason.SickDay));
        Assert.Equal("\"placement\"", Ser(PayPeriod.Placement));
        Assert.Equal("\"either\"", Ser(Hours.Either));
        Assert.Equal("\"seed\"", Ser(Origin.Seed));
        Assert.Equal("\"skipped\"", Ser(QueueState.Skipped));
        Assert.Equal(Group.FairChance, JsonSerializer.Deserialize<Group>("\"fair-chance\"", Json.Options));
    }

    [Fact]
    public void Every_enum_value_has_a_distinct_wire_name_that_round_trips()
    {
        foreach (var type in typeof(Role).Assembly.GetTypes().Where(t => t.IsEnum && t.Namespace == typeof(Role).Namespace))
        {
            var wire = new HashSet<string>();
            foreach (var value in Enum.GetValues(type))
            {
                var text = JsonSerializer.Serialize(value, type, Json.Options);
                Assert.True(wire.Add(text), $"{type.Name} repeats {text}");
                Assert.Equal(value, JsonSerializer.Deserialize(text, type, Json.Options));
            }
        }
    }

    [Fact]
    public void Member_round_trips_in_camel_case()
    {
        var member = new Member(
            Guid.NewGuid(), "Ada Lovelace", "ada@example.test", "555-0100", Location.Toronto, true,
            "Line cook", "About me",
            [new Skill(Category.Culinary, "Line cook", 4)],
            [new Credential(Guid.NewGuid(), CredentialKind.Certificate, "Smart Serve", "AGCO", "2024",
                new DateOnly(2027, 1, 31), true, new ProofMeta("p.pdf", 1234, "application/pdf", DateTimeOffset.Parse("2026-01-02T03:04:05Z")))],
            [WorkKind.Cover], Hours.Either, new DateOnly(2026, 12, 20), [Group.Student], "A friend",
            MembershipId.Standard, MemberStatus.Available, DateTimeOffset.Parse("2026-01-01T00:00:00Z"), null,
            [new Placement(Guid.NewGuid(), Guid.NewGuid(), "Cook", "Cafe", new DateOnly(2026, 2, 1), null, false, false)],
            new SignedAgreement(1, "Ada Lovelace", DateTimeOffset.Parse("2026-01-01T00:05:00Z")), null);

        var json = Ser(member);

        Assert.Contains("\"availableFrom\":\"2026-12-20\"", json);
        Assert.Contains("\"referredBy\":\"A friend\"", json);
        Assert.Contains("\"lastPlaced\":null", json);
        Assert.Contains("\"anyLocation\":true", json);
        Assert.Contains("\"expires\":\"2027-01-31\"", json);
        Assert.Contains("\"uploadedAt\":\"2026-01-02T03:04:05+00:00\"", json);
        Assert.Contains("\"hours\":\"either\"", json);
        Assert.Contains("\"agreement\":{\"version\":1,\"signedName\":\"Ada Lovelace\",\"signedAt\":\"2026-01-01T00:05:00+00:00\"}", json);
        Assert.Contains("\"phoneVerifiedAt\":null", json);
        Assert.Equal(json, Ser(JsonSerializer.Deserialize<Member>(json, Json.Options)));
    }

    [Fact]
    public void Employer_facing_line_entry_has_no_surname_or_contact_details_until_they_say_yes()
    {
        var json = Ser(new LineEntry("Ada", [new Skill(Category.Tech, "Dev", 2)], 0, true, QueueState.Offered, null, null, null, null));

        Assert.Equal(
            ["firstName", "skills", "tier", "sameCity", "state", "offeredAt", "respondBy", "stintStart", "stintEnd", "memberId", "approved", "applied", "hasResume", "contact"],
            JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Contains("\"contact\":null", json);
    }
}
