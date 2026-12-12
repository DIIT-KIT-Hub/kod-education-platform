using System.Text.RegularExpressions;
using MailKit.Net.Smtp;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Tells what a refusal of the mail server means for the queue (review R4-V03), by its reply code (RFC 5321 §4.2) and its
/// enhanced status code (RFC 3463, the <c>class.subject.detail</c> at the start of the reply's text): only a refusal of
/// this one message or its recipient drops the message; a temporary one tries it again later; one caused by the
/// cabinet's own side — its sign-in, its sender address, the protocol, the mail system or the network — would refuse
/// every message alike, so it drops none and tries the batch again after a pause. A refusal of one message is judged
/// once more against the others of its session by <see cref="SmtpEmailSender"/> (review R4-V03): the same refusal for
/// several recipients (<see cref="SameRefusal"/>) is the cabinet's side too.
/// </summary>
internal static partial class SmtpRefusals
{
    /// <summary>
    /// Classifies a refusal of the mail server.
    /// </summary>
    /// <param name="exception">The refusal.</param>
    /// <returns>What it means.</returns>
    public static SmtpRefusal Classify(SmtpCommandException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Classify(exception.ErrorCode, (int)exception.StatusCode, exception.ResponseText ?? exception.Message);
    }

    /// <summary>
    /// Classifies a refusal by the command it answered, its reply code and its text.
    /// </summary>
    /// <param name="error">What MailKit was doing: the sender, a recipient, the message, or something else.</param>
    /// <param name="code">The reply code.</param>
    /// <param name="text">The reply's text (the enhanced status code first, if the server sends one).</param>
    /// <returns>What it means.</returns>
    public static SmtpRefusal Classify(SmtpErrorCode error, int code, string? text)
    {
        if (code is < 500 or > 599)
        {
            // 4xx: a temporary condition (RFC 5321 §4.2.1); anything outside 5xx is no final answer either.
            return SmtpRefusal.Transient;
        }

        // The cabinet's own sign-in or transport security (530 authentication or STARTTLS required, 534 mechanism too
        // weak, 535 wrong credentials, 538 encryption required): every message would be refused.
        if (code is 530 or 534 or 535 or 538)
        {
            return SmtpRefusal.Ours;
        }

        if (error is SmtpErrorCode.SenderNotAccepted or SmtpErrorCode.UnexpectedStatusCode)
        {
            // MAIL FROM refused (the sender address, the account's right to send from it) or an answer to the greeting
            // or a command of the session: the configuration, not this message.
            return SmtpRefusal.Ours;
        }

        if (EnhancedStatus().Match(text ?? string.Empty) is { Success: true } match && match.Groups["class"].Value == "5")
        {
            var subject = int.Parse(match.Groups["subject"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
            var detail = int.Parse(match.Groups["detail"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
            return (subject, detail) switch
            {
                // Addressing: the destination mailbox or system (5.1.1–5.1.6, 5.1.10) is this recipient's; the
                // sender's (5.1.7, 5.1.8) is ours.
                (1, 7) or (1, 8) => SmtpRefusal.Ours,
                (1, _) => SmtpRefusal.Permanent,

                // Mailbox: full (5.2.2) may clear; disabled (5.2.1), a message over its limit (5.2.3) do not.
                (2, 2) => SmtpRefusal.Transient,
                (2, _) => SmtpRefusal.Permanent,

                // Mail system (5.3.x) and network and routing (5.4.x): the systems on the way, tried again later — a
                // message too big for the system (5.3.4) only for this message.
                (3, 4) => SmtpRefusal.Permanent,
                (3, _) or (4, _) => SmtpRefusal.Transient,

                // Protocol (5.5.x): the cabinet's conversation with the server.
                (5, _) => SmtpRefusal.Ours,

                // Content (5.6.x): this message.
                (6, _) => SmtpRefusal.Permanent,

                // Security and policy (5.7.x): authentication, its mechanism, encryption or the sender's credentials
                // are ours (5.7.0 with 530 is caught above; 5.7.8 credentials, 5.7.9 mechanism, 5.7.10 encryption,
                // 5.7.11 encryption required, 5.7.12 password transition); the rest refuses this message or recipient
                // by policy.
                (7, 8) or (7, 9) or (7, 10) or (7, 11) or (7, 12) => SmtpRefusal.Ours,
                (7, _) => SmtpRefusal.Permanent,
                _ => ByReplyCode(error, code),
            };
        }

        return ByReplyCode(error, code);
    }

    /// <summary>
    /// The enhanced status code of a reply (RFC 3463), if its text begins with one.
    /// </summary>
    /// <param name="text">The reply's text.</param>
    /// <returns>The code (<c>5.1.1</c>), or <see langword="null"/>.</returns>
    public static string? EnhancedStatusOf(string? text)
        => EnhancedStatus().Match(text ?? string.Empty) is { Success: true } match
            ? FormattableString.Invariant($"{match.Groups["class"].Value}.{match.Groups["subject"].Value}.{match.Groups["detail"].Value}")
            : null;

    /// <summary>
    /// What makes two refusals of a session the same one (review R4-V03): the command refused, the reply code and the
    /// enhanced status code — never the text, which often names the recipient.
    /// </summary>
    /// <param name="exception">The refusal.</param>
    /// <returns>Its key, and whether it is about a mailbox (5.1.x addressing, 5.2.x mailbox status): such refusals of
    /// one domain are told apart only by the domain, since a list of mistyped addresses of one organization is refused
    /// alike for each of them.</returns>
    public static (string Key, bool Mailbox) SameRefusal(SmtpCommandException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var enhanced = EnhancedStatusOf(exception.ResponseText ?? exception.Message);
        var key = FormattableString.Invariant($"{exception.ErrorCode} {(int)exception.StatusCode} {enhanced}");
        return (key, enhanced is not null && (enhanced.StartsWith("5.1.", StringComparison.Ordinal) || enhanced.StartsWith("5.2.", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Describes a refusal for the queue (no address, no text): the exception, the reply code and the enhanced status
    /// code.
    /// </summary>
    /// <param name="exception">The refusal.</param>
    /// <returns>The description (<c>SmtpCommandException 550 5.1.1</c>).</returns>
    public static string Describe(SmtpCommandException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var enhanced = EnhancedStatusOf(exception.ResponseText ?? exception.Message);
        return FormattableString.Invariant($"{nameof(SmtpCommandException)} {(int)exception.StatusCode}{(enhanced is null ? string.Empty : " " + enhanced)}");
    }

    /// <summary>
    /// Classifies a refusal without an enhanced status code by its reply code (RFC 5321 §4.2.3).
    /// </summary>
    /// <param name="error">What MailKit was doing.</param>
    /// <param name="code">The reply code.</param>
    /// <returns>What it means.</returns>
    private static SmtpRefusal ByReplyCode(SmtpErrorCode error, int code) => code switch
    {
        // Syntax errors, commands not implemented or out of sequence, unknown parameters: the conversation — but a
        // recipient's address the server cannot parse (501 to RCPT TO) is that recipient's.
        501 when error == SmtpErrorCode.RecipientNotAccepted => SmtpRefusal.Permanent,
        500 or 501 or 502 or 503 or 504 or 555 => SmtpRefusal.Ours,

        // Mailbox unavailable, not local, name not allowed: the recipient (or, for the message, its content).
        550 or 551 or 553 => SmtpRefusal.Permanent,

        // Storage exceeded (552) and a failed transaction (554) with no detail: may pass later.
        552 or 554 => SmtpRefusal.Transient,
        _ => error == SmtpErrorCode.RecipientNotAccepted ? SmtpRefusal.Permanent : SmtpRefusal.Transient,
    };

    /// <summary>
    /// The enhanced status code at the start of a reply's text (RFC 3463: <c>class "." subject "." detail</c>).
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^\s*(?<class>[245])\.(?<subject>\d{1,3})\.(?<detail>\d{1,3})\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex EnhancedStatus();
}
