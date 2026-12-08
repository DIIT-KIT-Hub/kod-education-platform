using System.Security.Cryptography;
using System.Text;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Identity.Auth.Activation.Domain;

/// <summary>
/// One request of an activation code: the code sent to an address (kept encrypted), its lifetime, the failed attempts
/// and whether it was entered correctly. A row is written for every request, also for addresses without an account
/// waiting for activation (<see cref="UserId"/> is then <see langword="null"/> and no e-mail is sent), so the answers,
/// the limits and the timing are the same for every address and reveal nothing about which accounts exist.
/// </summary>
/// <remarks>
/// Only the newest request of an address is valid (the requests of other browsers aside). Rows are deleted after the
/// password is set and, at the latest, a day after the request (they are counted for the hourly limit until then).
/// </remarks>
[AuditIgnore]
public sealed class ActivationChallenge : Entity
{
    /// <summary>
    /// Length of <see cref="EmailHash"/> (hex SHA-256).
    /// </summary>
    public const int EmailHashLength = 64;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivationChallenge"/> class.
    /// </summary>
    /// <param name="emailHash">The SHA-256 of the normalized address (the address itself is not stored).</param>
    /// <param name="userId">The account waiting for activation, or <see langword="null"/> when there is none.</param>
    /// <param name="protectedCode">The code, encrypted with Data Protection.</param>
    /// <param name="createdAt">The moment of the request.</param>
    /// <param name="expiresAt">The end of the code's lifetime.</param>
    /// <param name="forOtherBrowser">Whether the request was made for another browser while the last code still stands:
    /// it has no account and no code matches it.</param>
    public ActivationChallenge(string emailHash, Guid? userId, byte[] protectedCode, DateTimeOffset createdAt, DateTimeOffset expiresAt, bool forOtherBrowser = false)
    {
        EmailHash = emailHash;
        UserId = forOtherBrowser ? null : userId;
        ProtectedCode = protectedCode;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        ForOtherBrowser = forOtherBrowser;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivationChallenge"/> class for EF Core materialization.
    /// </summary>
    private ActivationChallenge()
    {
        EmailHash = string.Empty;
        ProtectedCode = [];
    }

    /// <summary>
    /// Gets the SHA-256 (hex) of the normalized address.
    /// </summary>
    public string EmailHash { get; private set; }

    /// <summary>
    /// Gets the account waiting for activation, or <see langword="null"/> for an address without one.
    /// </summary>
    public Guid? UserId { get; private set; }

    /// <summary>
    /// Gets the code, encrypted with Data Protection (a database dump alone does not reveal it).
    /// </summary>
    public byte[] ProtectedCode { get; private set; }

    /// <summary>
    /// Gets the moment of the request.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets the end of the code's lifetime or, once verified, of the time left to choose the password.
    /// </summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the request was made by another browser during the pause between codes (review
    /// R1-N01): it never belongs to an account, so no code matches it, it does not replace the last code and is not
    /// counted among the codes of the hour (<c>MaxOtherBrowsersPerHour</c> limits these).
    /// </summary>
    public bool ForOtherBrowser { get; private set; }

    /// <summary>
    /// Gets the number of wrong codes entered.
    /// </summary>
    public int FailedAttempts { get; private set; }

    /// <summary>
    /// Gets the moment the right code was entered, or <see langword="null"/>.
    /// </summary>
    public DateTimeOffset? VerifiedAt { get; private set; }

    /// <summary>
    /// Gets the hex SHA-256 of the browser nonce of the ticket that entered the right code: only that browser may choose
    /// the password (other tickets of the same request, issued during the pause, cannot).
    /// </summary>
    public string? VerifiedBrowser { get; private set; }

    /// <summary>
    /// Determines whether the code can still be entered or, once verified, the password chosen.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <param name="maxFailedAttempts">The most wrong codes allowed.</param>
    /// <returns><see langword="true"/> while usable.</returns>
    public bool IsUsable(DateTimeOffset now, int maxFailedAttempts) => ExpiresAt > now && FailedAttempts < maxFailedAttempts;

    /// <summary>
    /// Counts a wrong code.
    /// </summary>
    public void RecordFailure() => FailedAttempts++;

    /// <summary>
    /// Marks the code as entered correctly and gives the owner time to choose the password.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <param name="passwordDeadline">The end of the time to choose the password.</param>
    /// <param name="browser">The hash of the nonce of the browser that entered the code.</param>
    public void MarkVerified(DateTimeOffset now, DateTimeOffset passwordDeadline, string browser)
    {
        VerifiedAt = now;
        ExpiresAt = passwordDeadline;
        VerifiedBrowser = browser;
    }

    /// <summary>
    /// Determines whether the code was entered by the browser with this nonce hash.
    /// </summary>
    /// <param name="browser">The hash of the browser's nonce.</param>
    /// <returns><see langword="true"/> when verified by that browser.</returns>
    public bool IsVerifiedBy(string browser)
        => VerifiedAt is not null && VerifiedBrowser is { } verified
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(verified), Encoding.ASCII.GetBytes(browser));
}
