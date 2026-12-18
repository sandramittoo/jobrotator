using JobRotator.Api.Config;
using JobRotator.Api.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace JobRotator.Tests.Services;

public class MailGuardTests
{
    [Theory]
    [InlineData("a@example.com")]
    [InlineData("a@Example.ORG")]
    [InlineData("a@example.net")]
    [InlineData("a@mail.example.com")]
    [InlineData("a@m1.example.test")]
    [InlineData("a@host.test")]
    [InlineData("deleted+0000@invalid")]
    [InlineData("a@x.invalid")]
    [InlineData("a@thing.example")]
    [InlineData("a@localhost")]
    [InlineData("a@box.localhost")]
    [InlineData("Ada <ada@example.test>")]
    [InlineData("a@example.com.")]
    [InlineData("no-at-sign")]
    public void Reserved_domains_are_never_mailed(string address) => Assert.True(MailGuard.IsReserved(address));

    [Theory]
    [InlineData("a@gmail.com")]
    [InlineData("a@notexample.com")]
    [InlineData("a@jobrotator.ca")]
    [InlineData("a@contest.com")]
    [InlineData("Ada <ada@real.ca>")]
    public void Real_domains_are_mailed(string address) => Assert.False(MailGuard.IsReserved(address));

    private static ResendMailer Mailer() => new(
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new AppOptions()), NullLogger<ResendMailer>.Instance);

    private static MailMessage To(params string[] to) => new(to, "s", "<p>h</p>", "t", null, []);

    [Fact]
    public async Task The_resend_mailer_skips_a_message_to_only_reserved_addresses()
    {
        // No IResend is registered: reaching for one would throw, so passing means nothing was sent.
        await Mailer().SendAsync(To("seed@example.com", "deleted+1@invalid"), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_resend_mailer_still_sends_to_a_real_address()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Mailer().SendAsync(To("seed@example.com", "real@jobrotator.ca"), TestContext.Current.CancellationToken));
    }
}
