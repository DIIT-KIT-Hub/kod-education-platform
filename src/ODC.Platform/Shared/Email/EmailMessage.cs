namespace ODC.Platform.Shared.Email;

/// <summary>
/// An e-mail to one person (every recipient gets their own copy, in their language, without the others' addresses).
/// </summary>
/// <param name="To">The address.</param>
/// <param name="ToName">The name of the recipient.</param>
/// <param name="Subject">The subject.</param>
/// <param name="Html">The HTML body.</param>
/// <param name="Text">The plain text body (mail programs without HTML).</param>
/// <param name="Priority">Which e-mails go first when many wait.</param>
/// <param name="UnsubscribeUrl">The address whose <c>POST</c> stops e-mails of this sort without a sign-in (RFC 8058, the
/// headers <c>List-Unsubscribe</c> and <c>List-Unsubscribe-Post</c>), or <see langword="null"/> for an e-mail nobody can
/// refuse (codes, security notices).</param>
public sealed record EmailMessage(string To, string ToName, string Subject, string Html, string Text, EmailPriority Priority = EmailPriority.Notice, string? UnsubscribeUrl = null);
