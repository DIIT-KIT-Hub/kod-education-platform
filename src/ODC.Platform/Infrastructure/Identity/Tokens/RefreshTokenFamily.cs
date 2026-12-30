using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Security;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The server-side state of one sign-in: the family of refresh tokens issued for it (RFC 9700 §4.14.2). Every refresh
/// rotates the token to the next <see cref="Generation"/>; presenting any older generation means a copy is in someone
/// else's hands, and the whole family is revoked. Deleting the row signs that browser out.
/// </summary>
/// <remarks>
/// The tokens themselves are not stored: a token of generation <c>n</c> is <c>HMAC-SHA256(key, id ‖ n)</c> with a random
/// per-family key that is kept encrypted with Data Protection, so every generation can be verified (and the current one
/// handed out again to a request that raced a rotation) while a database dump alone is useless.
/// </remarks>
public sealed class RefreshTokenFamily : Entity
{
    /// <summary>
    /// Maximum length of <see cref="UserAgent"/>.
    /// </summary>
    public const int UserAgentMaxLength = 512;

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshTokenFamily"/> class.
    /// </summary>
    /// <param name="userId">The user who signed in.</param>
    /// <param name="protectedKey">The family's MAC key, encrypted with Data Protection.</param>
    /// <param name="securityStamp">The security stamp of the user at sign-in.</param>
    /// <param name="authenticationMethod">The authentication method (RFC 8176 <c>amr</c>).</param>
    /// <param name="isPersistent">Whether the sign-in survives closing the browser.</param>
    /// <param name="createdAt">The sign-in moment (<c>auth_time</c>): the first confirmation with a second factor too, since
    /// no sign-in is completed without one.</param>
    /// <param name="expiresAt">The end of the idle timeout (never after the absolute lifetime).</param>
    /// <param name="ipAddress">The client IP address.</param>
    /// <param name="userAgent">The client user agent.</param>
    /// <param name="deviceSince">When the account first signed in on this device.</param>
    public RefreshTokenFamily(
        Guid userId,
        byte[] protectedKey,
        string securityStamp,
        string? authenticationMethod,
        bool isPersistent,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        string? ipAddress,
        string? userAgent,
        DateTimeOffset? deviceSince = null)
    {
        UserId = userId;
        ProtectedKey = protectedKey;
        SecurityStamp = securityStamp;
        AuthenticationMethod = authenticationMethod;
        IsPersistent = isPersistent;
        CreatedAt = createdAt;
        LastUsedAt = createdAt;
        LastActivityAt = createdAt;
        ConfirmedAt = createdAt;
        ExpiresAt = expiresAt;
        IpAddress = ipAddress;
        UserAgent = Cut(userAgent);
        DeviceSince = deviceSince;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshTokenFamily"/> class for EF Core materialization.
    /// </summary>
    private RefreshTokenFamily()
    {
        ProtectedKey = [];
        SecurityStamp = string.Empty;
    }

    /// <summary>
    /// Gets the user who signed in.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the family's MAC key, encrypted with Data Protection.
    /// </summary>
    public byte[] ProtectedKey { get; private set; }

    /// <summary>
    /// Gets the generation of the only valid refresh token (0 for the token issued at sign-in).
    /// </summary>
    public int Generation { get; private set; }

    /// <summary>
    /// Gets the moment of the last rotation.
    /// </summary>
    public DateTimeOffset? RotatedAt { get; private set; }

    /// <summary>
    /// Gets the security stamp of the user the family was issued for; after a new stamp (password change, block,
    /// "sign out everywhere") the family can no longer be refreshed.
    /// </summary>
    public string SecurityStamp { get; private set; }

    /// <summary>
    /// Gets the authentication method of the sign-in (RFC 8176).
    /// </summary>
    public string? AuthenticationMethod { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the sign-in survives closing the browser.
    /// </summary>
    public bool IsPersistent { get; private set; }

    /// <summary>
    /// Gets the sign-in moment; the absolute lifetime counts from it.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets the moment of the last refresh.
    /// </summary>
    public DateTimeOffset LastUsedAt { get; private set; }

    /// <summary>
    /// Gets the moment the person was last active (the sign-in, then what the client reports of the pointer and the
    /// keyboard: <see cref="RefreshTokenStore.RecordActivityAsync"/>). A refresh does not move it: an open page renews its
    /// tokens every few minutes with nobody in front of it, and the idle limit is about the person.
    /// </summary>
    public DateTimeOffset LastActivityAt { get; private set; }

    /// <summary>
    /// Gets the moment the person last proved with a second factor, in this sign-in, that it is them: the sign-in itself,
    /// then every confirmation of a sensitive action (<see cref="RefreshTokenStore.ConfirmAsync"/>, audit AUTH-01).
    /// <see langword="null"/> for a sign-in begun before the column existed: it confirms at its first such action.
    /// </summary>
    public DateTimeOffset? ConfirmedAt { get; private set; }

    /// <summary>
    /// Gets the moment the family expires: the idle timeout after <see cref="LastActivityAt"/>, never after the absolute
    /// lifetime.
    /// </summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>
    /// Gets the client IP address of the last refresh.
    /// </summary>
    public string? IpAddress { get; private set; }

    /// <summary>
    /// Gets the client user agent of the last refresh.
    /// </summary>
    public string? UserAgent { get; private set; }

    /// <summary>
    /// Gets the moment the account first signed in on this device, by the cookie its browser keeps: a sign-in on a new one ends
    /// no other of an earlier one (<see cref="FreshSignIns"/>). <see langword="null"/> for a sign-in begun before the column
    /// existed.
    /// </summary>
    public DateTimeOffset? DeviceSince { get; private set; }

    /// <summary>
    /// Gets when an already rotated token was accepted from another network or browser, or the cookie of a sign-in bound to
    /// its device came from one without the key (the owner is told once), or <see langword="null"/>.
    /// </summary>
#pragma warning disable S1144 // Entity Framework reads the column into it; it is written by one conditional statement.
    public DateTimeOffset? AnomalyReportedAt { get; private set; }

    /// <summary>
    /// Gets the public key of the device the sign-in is bound to (X.509 SubjectPublicKeyInfo), or <see langword="null"/>: the
    /// browser keeps none, or has not answered the offer yet. Written once, with <see cref="BoundAlgorithm"/> and
    /// <see cref="BoundAt"/>, by one statement that holds only while there is none.
    /// </summary>
    public byte[]? BoundKey { get; private set; }

    /// <summary>
    /// Gets the algorithm of the key's signatures, or <see langword="null"/> without a key.
    /// </summary>
    public DeviceKeyAlgorithm? BoundAlgorithm { get; private set; }

    /// <summary>
    /// Gets the moment the key was bound, or <see langword="null"/> without a key.
    /// </summary>
    public DateTimeOffset? BoundAt { get; private set; }
#pragma warning restore S1144

    /// <summary>
    /// Gets the moment the browser first renewed the sign-in with its key, or <see langword="null"/>. From then on nothing
    /// but the key renews it: the browser has shown that it does so by itself.
    /// </summary>
    public DateTimeOffset? BindingConfirmedAt { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the sign-in renews only with the key of its device.
    /// </summary>
    public bool NeedsDeviceProof => BindingConfirmedAt is not null;

    /// <summary>
    /// Moves the family to the next generation: the presented token becomes invalid. The end of the sign-in stays.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <param name="ipAddress">The client IP address.</param>
    /// <param name="userAgent">The client user agent.</param>
    public void Rotate(DateTimeOffset moment, string? ipAddress, string? userAgent)
    {
        Generation++;
        RotatedAt = moment;
        LastUsedAt = moment;
        IpAddress = ipAddress ?? IpAddress;
        UserAgent = Cut(userAgent) ?? UserAgent;
    }

    /// <summary>
    /// Remembers that the browser renewed the sign-in with its key; only the first time counts.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <exception cref="InvalidOperationException">The sign-in is bound to no key.</exception>
    public void ConfirmBinding(DateTimeOffset moment)
    {
        if (BoundKey is null)
        {
            throw new InvalidOperationException("The sign-in is bound to no device key.");
        }

        BindingConfirmedAt ??= moment;
    }

    /// <summary>
    /// Whether a request comes from another browser or network than the last refresh. The parallel requests of one browser
    /// share both; an address of the other IP version tells nothing (a browser of a network with both uses either).
    /// </summary>
    /// <param name="ipAddress">The client IP address of the request.</param>
    /// <param name="userAgent">The client user agent of the request.</param>
    /// <returns>The result.</returns>
    public bool IsElsewhere(string? ipAddress, string? userAgent)
        => !string.Equals(Cut(userAgent) ?? string.Empty, UserAgent ?? string.Empty, StringComparison.Ordinal)
            || ClientAddress.AreDifferentNetworks(ipAddress, IpAddress);

    /// <summary>
    /// Cuts a user agent to what is stored.
    /// </summary>
    /// <param name="userAgent">The user agent.</param>
    /// <returns>Its beginning.</returns>
    private static string? Cut(string? userAgent) => userAgent is { Length: > UserAgentMaxLength } ? userAgent[..UserAgentMaxLength] : userAgent;
}
