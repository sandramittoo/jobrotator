using System.Text.Json;
using JobRotator.Api.Services;
using Xunit;

namespace JobRotator.Tests.Services;

/// <summary>
/// The API trusts an email or phone only once Clerk has verified it. These read Clerk's user JSON
/// (the shape of GET /v1/users/{id}) the way a live response arrives.
/// </summary>
public class ClerkContactTests
{
    private static ClerkContact Read(string json) => ClerkHttpClient.ReadContact(JsonDocument.Parse(json).RootElement);

    [Fact]
    public void Reads_the_verified_primary_email_and_verified_phones()
    {
        var contact = Read("""
            {
              "primary_email_address_id": "idn_2",
              "email_addresses": [
                { "id": "idn_1", "email_address": "old@example.test", "verification": { "status": "verified" } },
                { "id": "idn_2", "email_address": "ada@example.test", "verification": { "status": "verified" } }
              ],
              "phone_numbers": [
                { "phone_number": "+14165550100", "verification": { "status": "verified" } },
                { "phone_number": "+14165550199", "verification": { "status": "unverified" } },
                { "phone_number": "+1 (416) 555-0100", "verification": { "status": "verified" } }
              ]
            }
            """);

        Assert.Equal("ada@example.test", contact.VerifiedEmail);
        Assert.Equal(["+14165550100"], contact.VerifiedPhones);
    }

    [Fact]
    public void An_unverified_primary_email_is_not_trusted()
    {
        var contact = Read("""
            {
              "primary_email_address_id": "idn_1",
              "email_addresses": [{ "id": "idn_1", "email_address": "boss@company.test", "verification": { "status": "unverified" } }],
              "phone_numbers": []
            }
            """);

        Assert.Null(contact.VerifiedEmail);
    }

    [Fact]
    public void Missing_or_null_fields_read_as_nothing_verified()
    {
        var contact = Read("""{ "primary_email_address_id": null, "email_addresses": [{ "id": "idn_1", "verification": null }] }""");

        Assert.Null(contact.VerifiedEmail);
        Assert.Empty(contact.VerifiedPhones);
    }
}
