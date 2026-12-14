using MailKit.Net.Smtp;
using ODC.Platform.Infrastructure.Email;

namespace ODC.UnitTests.Platform.Infrastructure.Email;

/// <summary>
/// What a refusal of the mail server means for the queue (review R4-V03): only a refusal of the one message or its
/// recipient drops it; a temporary one keeps it; one of the cabinet's own side before the sender was accepted (the
/// sign-in, <c>MAIL FROM</c>) holds the queue — and nothing said to <c>RCPT TO</c>, <c>DATA</c> or the message ever does
/// (review R4-X01).
/// </summary>
public sealed class SmtpRefusalTests
{
    [Theory]
    [InlineData(SmtpCommand.RcptTo, 550, "5.1.1 No such user", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 553, "5.1.3 Bad destination mailbox address syntax", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 550, "5.2.1 Mailbox disabled", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 550, "5.7.1 Delivery not authorized, message refused", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 554, "5.7.1 <a@mail.example>: Relay access denied", "Permanent")]
    [InlineData(SmtpCommand.MessageData, 554, "5.7.1 Message rejected as spam", "Permanent")]
    [InlineData(SmtpCommand.MessageData, 554, "5.6.0 Content refused", "Permanent")]
    [InlineData(SmtpCommand.MessageData, 552, "5.3.4 Message too big for system", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 550, "No such user here", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 501, "Syntax error in the address", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 450, "4.2.1 Try again later", "Transient")]
    [InlineData(SmtpCommand.MessageData, 451, "4.3.0 Local error", "Transient")]

    // Review R4-Y03: a temporary refusal before the sender was accepted is the session's, not one message's.
    [InlineData(SmtpCommand.MailFrom, 451, "4.7.1 Try again later", "Ours")]
    [InlineData(SmtpCommand.MailFrom, 452, "4.3.1 Insufficient system storage", "Ours")]
    [InlineData(SmtpCommand.MailFrom, 421, "4.7.0 Too many connections", "Ours")]
    [InlineData(SmtpCommand.Auth, 454, "4.7.0 Temporary authentication failure", "Ours")]
    [InlineData(SmtpCommand.Data, 451, "4.3.0 Local error", "Transient")]
    [InlineData(SmtpCommand.RcptTo, 552, "5.2.2 Mailbox full", "Transient")]
    [InlineData(SmtpCommand.MessageData, 552, "Requested mail action aborted: exceeded storage allocation", "Transient")]
    [InlineData(SmtpCommand.MessageData, 554, "Transaction failed", "Transient")]
    [InlineData(SmtpCommand.MessageData, 554, "5.3.0 Mail system full", "Transient")]
    [InlineData(SmtpCommand.RcptTo, 554, "5.4.4 Unable to route", "Transient")]

    // Review R4-X01: Postfix's reject_non_fqdn_recipient (and a recipient the server cannot parse) refuses that address
    // with a protocol code — the recipient's, never the cabinet's; the other protocol codes of a transaction are for now.
    [InlineData(SmtpCommand.RcptTo, 504, "5.5.2 <ivan@ukrnet>: Recipient address rejected: need fully-qualified address", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 504, "<ivan@ukrnet>: Recipient address rejected: need fully-qualified address", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 501, "5.5.2 <ivan>: Syntax error", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 550, "5.5.0 Invalid recipient", "Permanent")]
    [InlineData(SmtpCommand.RcptTo, 503, "5.5.1 Error: need MAIL command", "Transient")]
    [InlineData(SmtpCommand.RcptTo, 555, "5.5.4 Unsupported option: NOTIFY", "Transient")]
    [InlineData(SmtpCommand.RcptTo, 500, "Syntax error, command unrecognized", "Transient")]
    [InlineData(SmtpCommand.Data, 503, "5.5.1 Bad sequence of commands", "Transient")]
    [InlineData(SmtpCommand.Data, 554, "5.5.1 Error: no valid recipients", "Transient")]
    [InlineData(SmtpCommand.MessageData, 500, "Syntax error, command unrecognized", "Transient")]

    // The cabinet's sign-in or sender said to a transaction whose sender was accepted: no address causes it, for now.
    [InlineData(SmtpCommand.RcptTo, 530, "5.7.0 Must issue a STARTTLS command first", "Transient")]
    [InlineData(SmtpCommand.MessageData, 535, "5.7.8 Authentication credentials invalid", "Transient")]
    [InlineData(SmtpCommand.RcptTo, 550, "5.7.8 Authentication credentials invalid", "Transient")]
    [InlineData(SmtpCommand.RcptTo, 550, "5.1.7 Bad sender's mailbox address syntax", "Transient")]

    // Before the sender was accepted: the cabinet's side, every message would be refused alike — except a message too
    // big, which MAIL FROM announces with its size.
    [InlineData(SmtpCommand.MailFrom, 530, "5.7.0 Authentication required", "Ours")]
    [InlineData(SmtpCommand.MailFrom, 550, "5.1.0 Sender address rejected", "Ours")]
    [InlineData(SmtpCommand.MailFrom, 553, "Sender is not allowed to relay", "Ours")]
    [InlineData(SmtpCommand.MailFrom, 503, "5.5.1 Error: nested MAIL command", "Ours")]
    [InlineData(SmtpCommand.MailFrom, 552, "5.3.4 Message size exceeds fixed limit", "Permanent")]
    [InlineData(SmtpCommand.Connect, 554, "No SMTP service here", "Ours")]
    [InlineData(SmtpCommand.Ehlo, 501, "5.5.4 Invalid domain name", "Ours")]
    [InlineData(SmtpCommand.Auth, 535, "5.7.8 Authentication credentials invalid", "Ours")]

    // A command outside a transaction or one MailKit did not name: for now, nothing waits.
    [InlineData(SmtpCommand.Rset, 500, "Syntax error", "Transient")]
    [InlineData(SmtpCommand.Unknown, 554, "Transaction failed", "Transient")]
    public void A_refusal_is_classified_by_its_command_reply_and_enhanced_status_code(SmtpCommand command, int code, string text, string expected)
    {
        Assert.Equal(expected, SmtpRefusals.Classify(command, code, text).ToString());
        Assert.Equal(expected, SmtpRefusals.Classify(new SmtpCommandException(ErrorOf(command), command, new SmtpResponse((SmtpStatusCode)code, text))).ToString());
    }

    [Theory]
    [InlineData(SmtpErrorCode.SenderNotAccepted, 550, "5.1.0 Sender address rejected", "Ours")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 504, "5.5.2 Recipient address rejected: need fully-qualified address", "Permanent")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, 550, "5.7.8 Authentication credentials invalid", "Transient")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, 503, "5.5.1 Bad sequence of commands", "Transient")]
    [InlineData(SmtpErrorCode.UnexpectedStatusCode, 554, "No SMTP service here", "Transient")]
    public void A_refusal_without_its_command_is_judged_by_the_command_its_error_code_names(SmtpErrorCode error, int code, string text, string expected)
    {
        var exception = new SmtpCommandException(error, (SmtpStatusCode)code, text);

        Assert.Equal(SmtpCommand.Unknown, exception.Command);
        Assert.Equal(expected, SmtpRefusals.Classify(exception).ToString());
    }

    [Fact]
    public void A_demand_for_a_sign_in_is_the_cabinets_side_only_before_the_sender_was_accepted()
    {
        // MailKit reports a 530 apart from the other refusals, naming the command it answered.
        var atSender = new SmtpServiceNotAuthenticatedException(SmtpCommand.MailFrom, new SmtpResponse((SmtpStatusCode)530, "5.7.0 Authentication required"));
        var atRecipient = new SmtpServiceNotAuthenticatedException(SmtpCommand.RcptTo, new SmtpResponse((SmtpStatusCode)530, "5.7.0 Authentication required"));

        Assert.Equal((SmtpRefusal.Ours, SmtpRefusal.Transient), (SmtpRefusals.Classify(atSender), SmtpRefusals.Classify(atRecipient)));
        Assert.Equal("SmtpServiceNotAuthenticatedException 530 5.7.0", SmtpRefusals.Describe(atSender));
    }

    [Fact]
    public void Refusals_of_a_session_are_the_same_by_their_command_and_codes_never_by_their_text()
    {
        // Review R4-V03: the session decides whether a refusal is the recipient's; the text often names the recipient.
        var relayA = new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, (SmtpStatusCode)554, "5.7.1 <a@mail.example>: Relay access denied");
        var relayB = new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, SmtpCommand.RcptTo, new SmtpResponse((SmtpStatusCode)554, "5.7.1 <b@post.example>: Relay access denied"));
        var unknown = new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, (SmtpStatusCode)550, "5.1.1 No such user");
        var disabled = new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, (SmtpStatusCode)550, "5.2.1 Mailbox disabled");
        var bare = new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, (SmtpStatusCode)550, "No such user here");

        // The command counts whether MailKit named it or its error code tells it.
        Assert.Equal(SmtpRefusals.SameRefusal(relayA), SmtpRefusals.SameRefusal(relayB));
        Assert.NotEqual(SmtpRefusals.SameRefusal(relayA).Key, SmtpRefusals.SameRefusal(unknown).Key);
        Assert.NotEqual(SmtpRefusals.SameRefusal(unknown).Key, SmtpRefusals.SameRefusal(bare).Key);

        // A refusal about a mailbox is told apart by the domain, any other by the recipient.
        Assert.Equal((false, true, true, false), (SmtpRefusals.SameRefusal(relayA).Mailbox, SmtpRefusals.SameRefusal(unknown).Mailbox, SmtpRefusals.SameRefusal(disabled).Mailbox, SmtpRefusals.SameRefusal(bare).Mailbox));

        // What the queue keeps names no address.
        Assert.Equal("SmtpCommandException 554 5.7.1", SmtpRefusals.Describe(relayA));
        Assert.Equal("SmtpCommandException 550", SmtpRefusals.Describe(bare));
        Assert.Equal("4.2.1", SmtpRefusals.EnhancedStatusOf(" 4.2.1 Try again later"));
        Assert.Null(SmtpRefusals.EnhancedStatusOf("Try again later"));
    }

    /// <summary>
    /// The error code MailKit gives a refusal of a command.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <returns>The error code.</returns>
    private static SmtpErrorCode ErrorOf(SmtpCommand command) => command switch
    {
        SmtpCommand.MailFrom => SmtpErrorCode.SenderNotAccepted,
        SmtpCommand.RcptTo => SmtpErrorCode.RecipientNotAccepted,
        SmtpCommand.MessageData => SmtpErrorCode.MessageNotAccepted,
        _ => SmtpErrorCode.UnexpectedStatusCode,
    };
}
