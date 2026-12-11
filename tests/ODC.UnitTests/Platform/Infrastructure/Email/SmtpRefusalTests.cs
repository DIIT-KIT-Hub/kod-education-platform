using MailKit.Net.Smtp;
using ODC.Platform.Infrastructure.Email;

namespace ODC.UnitTests.Platform.Infrastructure.Email;

/// <summary>
/// What a refusal of the mail server means for the queue (review R4-V03): only a refusal of the one message or its
/// recipient drops it; a temporary one keeps it; one of the cabinet's own side (sign-in, sender, protocol) drops nothing.
/// </summary>
public sealed class SmtpRefusalTests
{
    [Theory]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 550, "5.1.1 No such user", "Permanent")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 553, "5.1.3 Bad destination mailbox address syntax", "Permanent")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 550, "5.2.1 Mailbox disabled", "Permanent")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 550, "5.7.1 Delivery not authorized, message refused", "Permanent")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 554, "5.7.1 Message rejected as spam", "Permanent")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 554, "5.6.0 Content refused", "Permanent")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 552, "5.3.4 Message too big for system", "Permanent")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 550, "No such user here", "Permanent")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 501, "Syntax error in the address", "Permanent")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 450, "4.2.1 Try again later", "Transient")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 451, "4.3.0 Local error", "Transient")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 552, "5.2.2 Mailbox full", "Transient")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 552, "Requested mail action aborted: exceeded storage allocation", "Transient")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 554, "Transaction failed", "Transient")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 554, "5.3.0 Mail system full", "Transient")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 554, "5.4.4 Unable to route", "Transient")]
    [InlineData(SmtpErrorCode.SenderNotAccepted, 530, "5.7.0 Authentication required", "Ours")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 530, "5.7.0 Must issue a STARTTLS command first", "Ours")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 535, "5.7.8 Authentication credentials invalid", "Ours")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 550, "5.7.8 Authentication credentials invalid", "Ours")]
    [InlineData(SmtpErrorCode.SenderNotAccepted, 550, "5.1.0 Sender address rejected", "Ours")]
    [InlineData(SmtpErrorCode.SenderNotAccepted, 553, "Sender is not allowed to relay", "Ours")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 550, "5.1.7 Bad sender's mailbox address syntax", "Ours")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 503, "5.5.1 Bad sequence of commands", "Ours")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 500, "Syntax error, command unrecognized", "Ours")]
    [InlineData(SmtpErrorCode.UnexpectedStatusCode, 554, "No SMTP service here", "Ours")]
    public void A_refusal_is_classified_by_its_reply_and_enhanced_status_code(SmtpErrorCode error, int code, string text, string expected)
    {
        Assert.Equal(expected, SmtpRefusals.Classify(error, code, text).ToString());
        Assert.Equal(expected, SmtpRefusals.Classify(new SmtpCommandException(error, (SmtpStatusCode)code, text)).ToString());
    }
}
