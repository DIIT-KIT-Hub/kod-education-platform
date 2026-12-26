using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Shared.Email;

/// <summary>
/// E-mail settings (section <c>Email</c>). Without <see cref="Host"/> and <see cref="FromAddress"/> (or a
/// <see cref="PickupDirectory"/>) no e-mail is sent.
/// The password lives in user secrets or the environment, never in the settings files.
/// </summary>
public sealed class EmailOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Email";

    /// <summary>
    /// The longest <see cref="SiteUrl"/>, in bytes of UTF-8: the statement binding a taxpayer number names it and its
    /// token carries it.
    /// </summary>
    public const int SiteUrlMaxLength = 512;

    /// <summary>
    /// The error code of a request that needs an e-mail while none can be sent (<see cref="IsConfigured"/>).
    /// </summary>
    public const string UnavailableCode = "email_unavailable";

    /// <summary>
    /// Gets or sets the SMTP server (for Gmail <c>smtp.gmail.com</c>).
    /// </summary>
    public string? Host { get; set; }

    /// <summary>
    /// Gets or sets the SMTP port (587 with STARTTLS, 465 with TLS from the start).
    /// </summary>
    public int Port { get; set; } = 587;

    /// <summary>
    /// Gets or sets how the connection is protected.
    /// </summary>
    public EmailSecurity Security { get; set; } = EmailSecurity.StartTls;

    /// <summary>
    /// Gets or sets the file (PEM) of the authority that issued the mail server's certificate, for a server of the
    /// organization whose certificate no public authority issued. With it only a certificate of that authority is
    /// accepted, whatever the system's store holds, and no revocation is asked for (such an authority publishes none);
    /// without it the system's authorities decide and the revocation is checked.
    /// </summary>
    public string? CertificateAuthorityPath { get; set; }

    /// <summary>
    /// Gets or sets the SMTP account; empty when the server needs no sign-in.
    /// </summary>
    public string? UserName { get; set; }

    /// <summary>
    /// Gets or sets the SMTP password (for Gmail an app password of the account).
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// Gets or sets the sender address (for Gmail the account itself or one of its verified aliases).
    /// </summary>
    public string? FromAddress { get; set; }

    /// <summary>
    /// Gets or sets the sender name.
    /// </summary>
    public string FromName { get; set; } = "КОД";

    /// <summary>
    /// Gets or sets the selector of the DKIM key the mail server signs with; when set, the command <c>email domain</c>
    /// checks its record too.
    /// </summary>
    [RegularExpression("^[A-Za-z0-9]([A-Za-z0-9._-]{0,61}[A-Za-z0-9])?$")]
    public string? DkimSelector { get; set; }

    /// <summary>
    /// Gets or sets the public address of the cabinet, used in the links of e-mails and named by the statement that binds a
    /// taxpayer number (at most <see cref="SiteUrlMaxLength"/> bytes).
    /// </summary>
    public string SiteUrl { get; set; } = "https://localhost:7180";

    /// <summary>
    /// Gets or sets a folder (relative to the content root) where e-mails are written as <c>.eml</c> files instead of being
    /// sent: for development and tests, so activation codes can be read without a mail server. Takes precedence over SMTP.
    /// </summary>
    public string? PickupDirectory { get; set; }

    /// <summary>
    /// Gets or sets how many days an e-mail nobody could be sent (dead) is kept for the operator with its recipient and
    /// text, encrypted (audit finding DB-13).
    /// </summary>
    [Range(1, 365)]
    public int DeadRetentionDays { get; set; } = 30;

    /// <summary>
    /// Gets a value indicating whether e-mails go to <see cref="PickupDirectory"/>.
    /// </summary>
    public bool UsesPickupDirectory => !string.IsNullOrWhiteSpace(PickupDirectory);

    /// <summary>
    /// Gets a value indicating whether e-mail can be sent.
    /// </summary>
    public bool IsConfigured => UsesPickupDirectory || (!string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(FromAddress));
}
