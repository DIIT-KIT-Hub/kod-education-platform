using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Shared.Domain.Users;

/// <summary>
/// A passkey of an account (WebAuthn credential): the public half of a key pair whose private half never leaves the
/// person's device or password manager. The device asks for its PIN, fingerprint or face before every use, so a passkey
/// is two factors at once (something one has and something one knows or is) and signs in without a password and a code.
/// Nothing here is a secret: whoever reads the row can sign in nowhere.
/// </summary>
public sealed class Passkey : Entity
{
    /// <summary>
    /// The longest name.
    /// </summary>
    public const int NameMaxLength = 64;

    /// <summary>
    /// The longest credential identifier (WebAuthn Level 3, §4).
    /// </summary>
    public const int CredentialIdMaxLength = 1023;

    /// <summary>
    /// The most passkeys of one account.
    /// </summary>
    public const int MaxPerAccount = 10;

    /// <summary>
    /// The unique index of the credential identifiers.
    /// </summary>
    public const string CredentialIndex = "ix_passkeys_credential_id";

    /// <summary>
    /// Initializes a new instance of the <see cref="Passkey"/> class.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="credentialId">The credential's identifier.</param>
    /// <param name="publicKey">The public key (COSE).</param>
    /// <param name="name">The name the person gave it.</param>
    /// <param name="signCount">The authenticator's signature counter.</param>
    /// <param name="transports">How the browser reaches the authenticator.</param>
    /// <param name="isBackupEligible">Whether the passkey may be synchronized between devices.</param>
    /// <param name="isBackedUp">Whether it is synchronized now.</param>
    /// <param name="createdAt">When it was added.</param>
    public Passkey(
        Guid userId,
        byte[] credentialId,
        byte[] publicKey,
        string name,
        uint signCount,
        string[]? transports,
        bool isBackupEligible,
        bool isBackedUp,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(credentialId);
        ArgumentNullException.ThrowIfNull(publicKey);
        UserId = userId;
        CredentialId = credentialId;
        PublicKey = publicKey;
        Name = Guard.Text(name, NameMaxLength, "Назва ключа доступу");
        SignCount = signCount;
        Transports = transports is { Length: > 0 } ? string.Join(' ', transports) : null;
        IsBackupEligible = isBackupEligible;
        IsBackedUp = isBackedUp;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Passkey"/> class for EF Core.
    /// </summary>
    private Passkey()
    {
    }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the credential's identifier, chosen by the authenticator.
    /// </summary>
    [AuditMask]
    public byte[] CredentialId { get; private set; } = [];

    /// <summary>
    /// Gets the public key (COSE).
    /// </summary>
    [AuditMask]
    public byte[] PublicKey { get; private set; } = [];

    /// <summary>
    /// Gets the name the person gave it.
    /// </summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the authenticator's signature counter at the last use; 0 for authenticators that keep none (synchronized
    /// passkeys).
    /// </summary>
    [AuditIgnore]
    public long SignCount { get; private set; }

    /// <summary>
    /// Gets how the browser reaches the authenticator (WebAuthn transports, separated by spaces), a hint for the browser.
    /// </summary>
    public string? Transports { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the passkey may be synchronized between devices. It never changes.
    /// </summary>
    public bool IsBackupEligible { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the passkey is synchronized (it outlives the loss of one device).
    /// </summary>
    [AuditIgnore]
    public bool IsBackedUp { get; private set; }

    /// <summary>
    /// Gets when it was added.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets when it last signed in.
    /// </summary>
    [AuditIgnore]
    public DateTimeOffset? LastUsedAt { get; private set; }

    /// <summary>
    /// Records a use. The counter of an authenticator that keeps one must grow: the same or a smaller one means a copy of
    /// the key, or a parallel request that came first.
    /// </summary>
    /// <param name="signCount">The counter of this use.</param>
    /// <param name="isBackedUp">Whether the passkey is synchronized now.</param>
    /// <param name="now">The moment.</param>
    /// <returns><see langword="false"/> when the counter did not grow: the use must be refused.</returns>
    public bool RecordUse(uint signCount, bool isBackedUp, DateTimeOffset now)
    {
        if ((signCount != 0 || SignCount != 0) && signCount <= SignCount)
        {
            return false;
        }

        SignCount = signCount;
        IsBackedUp = isBackedUp;
        LastUsedAt = now;
        return true;
    }
}
