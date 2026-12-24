using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Notifications.Telegram.Domain;

/// <summary>
/// The one-time code a person carries to the bot to link the chat (master database): 256 random bits kept only as their
/// SHA-256, for ten minutes, for one account while its security stamp stays. A new code replaces the one before.
/// </summary>
[AuditIgnore]
public sealed class TelegramLinkCode
{
    /// <summary>
    /// The length of <see cref="CodeHash"/>: a SHA-256 in base64url.
    /// </summary>
    public const int HashLength = 43;

    /// <summary>
    /// The longest <see cref="StampFingerprint"/>.
    /// </summary>
    public const int StampMaxLength = 64;

    /// <summary>
    /// Initializes a new instance of the <see cref="TelegramLinkCode"/> class.
    /// </summary>
    /// <param name="userId">The account (a <see cref="User"/>).</param>
    /// <param name="codeHash">The SHA-256 of the code.</param>
    /// <param name="stampFingerprint">The fingerprint of the account's security stamp.</param>
    /// <param name="expiresAt">The end of the code.</param>
    public TelegramLinkCode(Guid userId, string codeHash, string stampFingerprint, DateTimeOffset expiresAt)
    {
        UserId = userId;
        CodeHash = codeHash;
        StampFingerprint = stampFingerprint;
        ExpiresAt = expiresAt;
    }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the code.
    /// </summary>
    public string CodeHash { get; private set; }

    /// <summary>
    /// Gets the fingerprint of the security stamp the code was made under: a new password or ended sessions stop it.
    /// </summary>
    public string StampFingerprint { get; private set; }

    /// <summary>
    /// Gets the end of the code.
    /// </summary>
    public DateTimeOffset ExpiresAt { get; private set; }
}
