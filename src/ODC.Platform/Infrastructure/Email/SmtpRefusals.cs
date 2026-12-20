using System.Globalization;
using System.Text.RegularExpressions;
using MailKit.Net.Smtp;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Tells what a refusal of the mail server means for the queue (review R4-V03), by the command it answered, its reply
/// code (RFC 5321 §4.2) and its enhanced status code (RFC 3463, the <c>class.subject.detail</c> at the start of the reply's
/// text). The command decides first (review R4-X01): only a refusal before the server accepted the sender — the greeting,
/// <c>EHLO</c>, <c>STARTTLS</c>, the sign-in and <c>MAIL FROM</c> itself — is the cabinet's side or the session's that
/// would refuse every message, for good or for now (<see cref="SmtpRefusal.Ours"/>: the queue waits; review R4-Y03 for a
/// 4xx there); once the sender was accepted, a refusal of <c>RCPT TO</c>,
/// <c>DATA</c> or the message belongs to that message — dropped when it is this message's or its recipient's for good, else
/// tried again later — and never holds the others (formerly a protocol code such as Postfix's <c>504 5.5.2</c> to a
/// recipient without a full domain paused all mail for some sixteen hours). A refusal for good is judged once more
/// against the others of its session by <see cref="SmtpEmailSender"/> (review R4-V03): the same refusal for several
/// recipients (<see cref="SameRefusal"/>) is the server refusing the cabinet, and its messages are tried again later; so
/// is one with which the server closed a session that had delivered nothing (review R4-A02): it shows no more about the
/// recipient than a refusal of the session would.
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
        return Classify(CommandOf(exception), (int)exception.StatusCode, exception.ResponseText ?? exception.Message);
    }

    /// <summary>
    /// Classifies the server's demand for a sign-in (530; MailKit reports it apart from the other refusals).
    /// </summary>
    /// <param name="exception">The demand.</param>
    /// <returns>What it means: the cabinet's side before the sender was accepted, else a refusal of that message's
    /// transaction that holds nothing (no address causes it).</returns>
    public static SmtpRefusal Classify(SmtpServiceNotAuthenticatedException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Classify(exception.Command, (int)exception.StatusCode, exception.ResponseText ?? exception.Message);
    }

    /// <summary>
    /// Classifies a refusal by the command it answered, its reply code and its text.
    /// </summary>
    /// <param name="command">The command refused (<see cref="SmtpCommand.Unknown"/> when MailKit did not say).</param>
    /// <param name="code">The reply code.</param>
    /// <param name="text">The reply's text (the enhanced status code first, if the server sends one).</param>
    /// <returns>What it means.</returns>
    public static SmtpRefusal Classify(SmtpCommand command, int code, string? text)
    {
        if (code is < 500 or > 599)
        {
            // 4xx: a temporary condition (RFC 5321 §4.2.1); anything outside 5xx is no final answer either. Before the
            // sender was accepted it is the session's, not this message's (review R4-Y03: a "451 4.3.2" or "452 4.3.1" to
            // MAIL FROM counted an attempt for every message of the batch): every message would meet it alike, so it
            // holds the batch like a refusal of the cabinet's side there, only this message counting an attempt.
            return code is >= 400 and <= 499 && IsBeforeSender(command) ? SmtpRefusal.Ours : SmtpRefusal.Transient;
        }

        return command switch
        {
            // Before the sender was accepted: the greeting, the session's own commands, the sign-in — every message would
            // be refused alike (the connect phase is held by the sender without asking; listed for completeness).
            SmtpCommand.Connect or SmtpCommand.Ehlo or SmtpCommand.Helo or SmtpCommand.StartTls or SmtpCommand.Auth => SmtpRefusal.Ours,
            SmtpCommand.MailFrom => OfSender(code, text),
            SmtpCommand.RcptTo or SmtpCommand.Data or SmtpCommand.MessageData or SmtpCommand.Bdat => OfTransaction(command, code, text),

            // RSET, NOOP and the rest, or a command MailKit did not name: neither this message's nor a proof that the
            // server refuses the cabinet — the message is tried again later, nothing else waits for it.
            _ => SmtpRefusal.Transient,
        };
    }

    /// <summary>
    /// The enhanced status code of a reply (RFC 3463), if its text begins with one.
    /// </summary>
    /// <param name="text">The reply's text.</param>
    /// <returns>The code (<c>5.1.1</c>), or <see langword="null"/>.</returns>
    public static string? EnhancedStatusOf(string? text)
        => EnhancedStatus().Match(text ?? string.Empty) is { Success: true } match
            ? string.Create(CultureInfo.InvariantCulture, $"{match.Groups["class"].Value}.{match.Groups["subject"].Value}.{match.Groups["detail"].Value}")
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
        var key = string.Create(CultureInfo.InvariantCulture, $"{CommandOf(exception)} {(int)exception.StatusCode} {enhanced}");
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
        return Describe(nameof(SmtpCommandException), (int)exception.StatusCode, exception.ResponseText ?? exception.Message);
    }

    /// <summary>
    /// Describes the server's demand for a sign-in for the queue (no address, no text).
    /// </summary>
    /// <param name="exception">The demand.</param>
    /// <returns>The description (<c>SmtpServiceNotAuthenticatedException 530 5.7.0</c>).</returns>
    public static string Describe(SmtpServiceNotAuthenticatedException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Describe(nameof(SmtpServiceNotAuthenticatedException), (int)exception.StatusCode, exception.ResponseText ?? exception.Message);
    }

    /// <summary>
    /// The command a refusal answered: as MailKit names it, else as its error code tells (an exception made without the
    /// command).
    /// </summary>
    /// <param name="exception">The refusal.</param>
    /// <returns>The command, or <see cref="SmtpCommand.Unknown"/>.</returns>
    public static SmtpCommand CommandOf(SmtpCommandException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception.Command != SmtpCommand.Unknown)
        {
            return exception.Command;
        }

        return exception.ErrorCode switch
        {
            SmtpErrorCode.SenderNotAccepted => SmtpCommand.MailFrom,
            SmtpErrorCode.RecipientNotAccepted => SmtpCommand.RcptTo,
            SmtpErrorCode.MessageNotAccepted => SmtpCommand.MessageData,
            _ => SmtpCommand.Unknown,
        };
    }

    /// <summary>
    /// Tells whether a command comes before the server accepted the sender: the greeting, the session's own commands,
    /// the sign-in and <c>MAIL FROM</c> itself.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <returns>Whether a refusal of it is the session's rather than one message's.</returns>
    private static bool IsBeforeSender(SmtpCommand command)
        => command is SmtpCommand.Connect or SmtpCommand.Ehlo or SmtpCommand.Helo or SmtpCommand.StartTls or SmtpCommand.Auth or SmtpCommand.MailFrom;

    /// <summary>
    /// Describes a refusal (no address, no text).
    /// </summary>
    /// <param name="name">The name of the exception.</param>
    /// <param name="code">The reply code.</param>
    /// <param name="text">The reply's text.</param>
    /// <returns>The description.</returns>
    private static string Describe(string name, int code, string? text)
    {
        var enhanced = EnhancedStatusOf(text);
        return string.Create(CultureInfo.InvariantCulture, $"{name} {code}{(enhanced is null ? string.Empty : " " + enhanced)}");
    }

    /// <summary>
    /// Classifies a refusal of <c>MAIL FROM</c>: the cabinet's sender address, its account's right to send from it or
    /// the server's demand for a sign-in — every message would be refused alike —, except a message too big, which the
    /// command announces with its size (RFC 1870).
    /// </summary>
    /// <param name="code">The reply code (5xx).</param>
    /// <param name="text">The reply's text.</param>
    /// <returns>What it means.</returns>
    private static SmtpRefusal OfSender(int code, string? text)
    {
        if (code == 552 || EnhancedStatusOf(text) is "5.3.4" or "5.2.3")
        {
            return SmtpRefusal.Permanent;
        }

        return SmtpRefusal.Ours;
    }

    /// <summary>
    /// Classifies a refusal of a transaction whose sender the server accepted (<c>RCPT TO</c>, <c>DATA</c>, the
    /// message): it belongs to that message (review R4-X01) — for good when it is this message's or its recipient's
    /// (the mailbox, the address, the content, the recipient's policy), else for now. A code of the cabinet's own side
    /// here (its sign-in, its sender, the protocol) is for now: the server took the sender, so it refuses no other
    /// message for it, and no address causes it.
    /// </summary>
    /// <param name="command">The command refused.</param>
    /// <param name="code">The reply code (5xx).</param>
    /// <param name="text">The reply's text.</param>
    /// <returns><see cref="SmtpRefusal.Permanent"/> or <see cref="SmtpRefusal.Transient"/>, never
    /// <see cref="SmtpRefusal.Ours"/>.</returns>
    private static SmtpRefusal OfTransaction(SmtpCommand command, int code, string? text)
    {
        // The cabinet's sign-in or transport security (530 authentication or STARTTLS required, 534 mechanism too weak,
        // 535 wrong credentials, 538 encryption required).
        if (code is 530 or 534 or 535 or 538)
        {
            return SmtpRefusal.Transient;
        }

        if (EnhancedStatus().Match(text ?? string.Empty) is { Success: true } match && match.Groups["class"].Value == "5")
        {
            var subject = int.Parse(match.Groups["subject"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
            var detail = int.Parse(match.Groups["detail"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
            return (subject, detail) switch
            {
                // Addressing: the destination mailbox or system (5.1.1–5.1.6, 5.1.10) is this recipient's; the
                // sender's (5.1.7, 5.1.8) is the cabinet's, for now.
                (1, 7) or (1, 8) => SmtpRefusal.Transient,
                (1, _) => SmtpRefusal.Permanent,

                // Mailbox: full (5.2.2) may clear; disabled (5.2.1), a message over its limit (5.2.3) do not.
                (2, 2) => SmtpRefusal.Transient,
                (2, _) => SmtpRefusal.Permanent,

                // Mail system (5.3.x) and network and routing (5.4.x): the systems on the way, tried again later — a
                // message too big for the system (5.3.4) only for this message.
                (3, 4) => SmtpRefusal.Permanent,
                (3, _) or (4, _) => SmtpRefusal.Transient,

                // Protocol (5.5.x): for a recipient, its reply code tells whether its address was refused (Postfix's
                // "504 5.5.2 need fully-qualified address", "501 5.5.2 syntax error"); otherwise the conversation, for now.
                (5, _) when command == SmtpCommand.RcptTo => ByReplyCode(command, code),
                (5, _) => SmtpRefusal.Transient,

                // Content (5.6.x): this message.
                (6, _) => SmtpRefusal.Permanent,

                // Security and policy (5.7.x): the cabinet's credentials, mechanism or encryption (5.7.8 credentials,
                // 5.7.9 mechanism, 5.7.10 encryption, 5.7.11 encryption required, 5.7.12 password transition) are for
                // now; the rest refuses this message or recipient by policy.
                (7, 8) or (7, 9) or (7, 10) or (7, 11) or (7, 12) => SmtpRefusal.Transient,
                (7, _) => SmtpRefusal.Permanent,
                _ => ByReplyCode(command, code),
            };
        }

        return ByReplyCode(command, code);
    }

    /// <summary>
    /// Classifies a refusal of a transaction without a telling enhanced status code by its reply code (RFC 5321 §4.2.3).
    /// </summary>
    /// <param name="command">The command refused.</param>
    /// <param name="code">The reply code.</param>
    /// <returns>What it means.</returns>
    private static SmtpRefusal ByReplyCode(SmtpCommand command, int code) => code switch
    {
        // A recipient's address the server cannot parse (501) or will not take in that form (504: Postfix's
        // reject_non_fqdn_recipient) is that recipient's.
        501 or 504 when command == SmtpCommand.RcptTo => SmtpRefusal.Permanent,

        // Syntax errors, commands not implemented or out of sequence, unknown parameters: the conversation, for now.
        500 or 501 or 502 or 503 or 504 or 555 => SmtpRefusal.Transient,

        // Mailbox unavailable, not local, name not allowed: the recipient (or, for the message, its content).
        550 or 551 or 553 => SmtpRefusal.Permanent,

        // Storage exceeded (552) and a failed transaction (554) with no detail: may pass later.
        552 or 554 => SmtpRefusal.Transient,
        _ => command == SmtpCommand.RcptTo ? SmtpRefusal.Permanent : SmtpRefusal.Transient,
    };

    /// <summary>
    /// The enhanced status code at the start of a reply's text (RFC 3463: <c>class "." subject "." detail</c>).
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^\s*(?<class>[245])\.(?<subject>\d{1,3})\.(?<detail>\d{1,3})\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex EnhancedStatus();
}
