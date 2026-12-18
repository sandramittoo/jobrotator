using JobRotator.Api.Services;
using Xunit;

namespace JobRotator.Tests.Services;

public class MailTemplatesTests
{
    [Fact]
    public void Team_notification_lists_filled_fields_escaped_and_leaves_the_recipient_to_the_caller()
    {
        var m = MailTemplates.TeamNotification(
            "New message from A <b>\r\nBcc: x",
            [("Name", "Ada <script>"), ("Phone", null), ("Notes", ""), ("Message", "Line one\nLine two")],
            "ada@example.test");

        Assert.Empty(m.To);
        Assert.Equal("ada@example.test", m.ReplyTo);
        Assert.Equal("New message from A <b> Bcc: x", m.Subject);
        Assert.Contains("Ada &lt;script&gt;", m.Html);
        Assert.Contains("New message from A &lt;b&gt; Bcc: x", m.Html);
        Assert.DoesNotContain("Phone", m.Html);
        Assert.DoesNotContain("Notes", m.Text);
        Assert.Equal("Name: Ada <script>\nMessage: Line one\nLine two", m.Text);
        Assert.DoesNotContain('\u2014', m.Html + m.Text);
    }
}
