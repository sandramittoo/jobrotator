using JobRotator.Api.Domain;
using Xunit;

namespace JobRotator.Tests.Domain;

/// <summary>
/// One account per phone number only works if every way of typing a number comes out the same.
/// The site's toE164 (src/lib/platform/phone.ts) is tested with the same cases.
/// </summary>
public class PhoneNumbersTests
{
    [Theory]
    [InlineData("416-555-0100", "+14165550100")]
    [InlineData("(416) 555-0100", "+14165550100")]
    [InlineData("416.555.0100", "+14165550100")]
    [InlineData("1 416 555 0100", "+14165550100")]
    [InlineData("+1 416 555 0100", "+14165550100")]
    [InlineData("  +44 20 7946 0958 ", "+442079460958")]
    [InlineData("+876 555 0100", "+8765550100")]
    public void Spellings_of_a_number_agree(string typed, string e164) =>
        Assert.Equal(e164, PhoneNumbers.ToE164(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("call me")]
    [InlineData("555-0100")]
    [InlineData("2 416 555 0100")]
    [InlineData("+0 416 555 0100")]
    [InlineData("+1234567")]
    [InlineData("+1234567890123456")]
    public void Anything_else_is_not_a_number(string? typed) =>
        Assert.Null(PhoneNumbers.ToE164(typed));
}
