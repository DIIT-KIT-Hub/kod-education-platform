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
/// <para>
/// Only the newest request of an address holds a valid code; a request of another browser
/// (<see cref="ForOtherBrowser"/>) has no code of its own and is checked against that newest code. Rows are deleted a day
/// after the request (they are counted for the hourly limits until then), also after the password is set: deleting them
/// then would give the address fresh limits at once and so tell a stranger that it belongs to an account that was just
/// activated (review R1-V02).
/// </para>
/// <para>
/// What others can observe of a request never depends on the account (review R1-V02): a code entered in another
/// browser's request, or an activation that completed, ends what the code can open (<see cref="CodeEndedAt"/>), not the
/// request — it stays usable and answers like any wrong code until its own lifetime ends, as a request of an address
/// without an account does.
/// </para>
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
    /// it has no account and no code of its own (it is checked against the newest code of the address).</param>
    /// <param name="source">The stored form of the network the request came from (<see cref="Source"/>), or
    /// <see langword="null"/> when unknown.</param>
    public ActivationChallenge(string emailHash, Guid? userId, byte[] protectedCode, DateTimeOffset createdAt, DateTimeOffset expiresAt, bool forOtherBrowser = false, string? source = null)
    {
        EmailHash = emailHash;
        Source = source;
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
    /// Gets the hex SHA-256 of the client network the request came from (the key of <c>ClientAddress</c>: an IPv4
    /// address or an IPv6 /64; the address itself is not stored), or <see langword="null"/> for a request of an older
    /// version. The codes of an hour are budgeted per network as well as per address (review R1-N01), so a stranger who
    /// uses up the codes of their own network never keeps the owner, elsewhere, from getting one.
    /// </summary>
    public string? Source { get; private set; }

    /// <summary>
    /// Gets the account waiting for activation, or <see langword="null"/> for an address without one (and for a request of
    /// another browser until the code of the account is entered there).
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
    /// Gets a value indicating whether the request was made by another browser while the last code still stood (review
    /// R1-N01): no e-mail goes out for it, it does not replace the last code and is not counted among the codes of the
    /// hour (<c>MaxOtherBrowsersPerHour</c> per network and <c>MaxOtherBrowsersPerAddressPerHour</c> limit these). A code typed there is checked against the newest code of the
    /// address — the one in the owner's mailbox, so the owner, whichever browser they use, is never given a request
    /// their code does not open (review R1-Q04) — but its wrong codes are its own: a stranger never uses up the attempts
    /// of the browser that asked for the code.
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
    /// Gets when the code of this request stopped opening anything (it was entered in another browser's request, or the
    /// activation completed), or <see langword="null"/>. Only the code ends: the request answers on like a request whose
    /// code is wrong, so nobody else learns that the owner entered it (review R1-V02).
    /// </summary>
    public DateTimeOffset? CodeEndedAt { get; private set; }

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
    /// Counts a code check: reserved before the code is compared (review R1-V01), so no check goes uncounted.
    /// </summary>
    public void RecordFailure() => FailedAttempts++;

    /// <summary>
    /// Takes a reserved check back: the code was right.
    /// </summary>
    public void ReleaseFailure() => FailedAttempts = Math.Max(0, FailedAttempts - 1);

    /// <summary>
    /// Marks the code as entered correctly and gives the owner time to choose the password.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <param name="passwordDeadline">The end of the time to choose the password.</param>
    /// <param name="browser">The hash of the nonce of the browser that entered the code.</param>
    /// <param name="userId">The account whose code was entered (a request of another browser learns it now).</param>
    public void MarkVerified(DateTimeOffset now, DateTimeOffset passwordDeadline, string browser, Guid userId)
    {
        VerifiedAt = now;
        ExpiresAt = passwordDeadline;
        VerifiedBrowser = browser;
        UserId = userId;
    }

    /// <summary>
    /// Ends the code of this request: it was entered in another browser's request, so it opens nothing more. The request
    /// itself goes on answering like any request whose code is wrong (review R1-V02).
    /// </summary>
    /// <param name="now">The current moment.</param>
    public void EndCode(DateTimeOffset now) => CodeEndedAt ??= now;

    /// <summary>
    /// Closes the request when the activation completed: its code opens nothing more and, once verified, its password
    /// step is over.
    /// </summary>
    /// <param name="now">The current moment.</param>
    public void Close(DateTimeOffset now)
    {
        EndCode(now);
        if (VerifiedAt is not null && ExpiresAt > now)
        {
            ExpiresAt = now;
        }
    }

    /// <summary>
    /// Determines whether the code of this request can open the password step now: it was neither entered nor ended and
    /// has not expired (the wrong codes of this request's own browser do not end it for the others).
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <returns><see langword="true"/> while it can.</returns>
    public bool CanMatch(DateTimeOffset now) => !ForOtherBrowser && VerifiedAt is null && CodeEndedAt is null && ExpiresAt > now;

    /// <summary>
    /// Determines whether the code of this request stands as others see it: within its lifetime, whether or not it was
    /// entered or ended since (review R1-V02: the answers to others never tell that the owner entered it).
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <param name="codeLifetime">How long a code can be entered.</param>
    /// <returns><see langword="true"/> while it stands.</returns>
    public bool Stands(DateTimeOffset now, TimeSpan codeLifetime) => !ForOtherBrowser && CreatedAt + codeLifetime > now;

    /// <summary>
    /// Determines whether the code was entered by the browser with this nonce hash.
    /// </summary>
    /// <param name="browser">The hash of the browser's nonce.</param>
    /// <returns><see langword="true"/> when verified by that browser.</returns>
    public bool IsVerifiedBy(string browser)
        => VerifiedAt is not null && VerifiedBrowser is { } verified
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(verified), Encoding.ASCII.GetBytes(browser));
}
