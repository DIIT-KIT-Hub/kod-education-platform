using System.Text;
using MimeKit;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.UnitTests.Infrastructure.Email;

/// <summary>
/// The one-click unsubscribe of an e-mail (RFC 8058) and the parts of the layout a digest uses.
/// </summary>
public sealed class UnsubscribeHeaderTests
{
    /// <summary>
    /// The sender of the e-mails.
    /// </summary>
    private static readonly MailboxAddress Sender = new("КОД", "no-reply@odc.test");

    [Fact]
    public async Task An_e_mail_with_an_unsubscribe_address_names_it_whole_in_its_headers()
    {
        var url = "https://odc.test/api/v1/notifications/unsubscribe?token=" + new string('a', 300);

        var raw = await WriteAsync(new EmailMessage("person@odc.test", "Особа", "Тема", "<p>Текст</p>", "Текст", UnsubscribeUrl: url));

        Assert.Contains($"List-Unsubscribe: <{url}>\r\n", raw, StringComparison.Ordinal);
        Assert.Contains("List-Unsubscribe-Post: List-Unsubscribe=One-Click\r\n", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Any_other_e_mail_has_no_such_header()
        => Assert.DoesNotContain("List-Unsubscribe", await WriteAsync(new EmailMessage("person@odc.test", "Особа", "Тема", "<p>Текст</p>", "Текст")), StringComparison.Ordinal);

    [Fact]
    public void Sections_and_footer_links_are_in_both_forms_and_escaped()
    {
        var message = EmailLayout.Render("person@odc.test", "Особа", EmailPriority.Notice, new EmailContent(
            "Тема",
            "Позначка",
            "Заголовок",
            "Вступ",
            [],
            null,
            null,
            null,
            "Підпис",
            Sections: [new EmailSection("Розділ <1>", [new EmailLink("Наказ <b>", "https://odc.test/documents/5?a=1&b=2", "21 грудня")])],
            FooterLinks: [new EmailLink("Відписатися", "https://odc.test/unsubscribe#token=abc")]));

        Assert.Contains("Розділ &lt;1&gt;", message.Html, StringComparison.Ordinal);
        Assert.Contains("href=\"https://odc.test/documents/5?a=1&amp;b=2\"", message.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Наказ <b>", message.Html, StringComparison.Ordinal);
        Assert.Contains("href=\"https://odc.test/unsubscribe#token=abc\"", message.Html, StringComparison.Ordinal);
        Assert.Contains("- Наказ <b> (21 грудня)", message.Text, StringComparison.Ordinal);
        Assert.Contains("https://odc.test/documents/5?a=1&b=2", message.Text, StringComparison.Ordinal);

        // The line about telling the cabinet's e-mails from forged ones closes every e-mail, after the footer's links.
        Assert.Contains("Відписатися: https://odc.test/unsubscribe#token=abc", message.Text, StringComparison.Ordinal);
        Assert.EndsWith("/about-emails", message.Text.TrimEnd(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Writes an e-mail as it goes to the mail server.
    /// </summary>
    /// <param name="message">The e-mail.</param>
    /// <returns>Its source.</returns>
    private static async Task<string> WriteAsync(EmailMessage message)
    {
        using var mime = SmtpEmailSender.ToMime(Guid.NewGuid(), message, Sender);
        using var stream = new MemoryStream();
        var format = FormatOptions.Default.Clone();
        format.NewLineFormat = NewLineFormat.Dos;
        await mime.WriteToAsync(format, stream, TestContext.Current.CancellationToken);
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
