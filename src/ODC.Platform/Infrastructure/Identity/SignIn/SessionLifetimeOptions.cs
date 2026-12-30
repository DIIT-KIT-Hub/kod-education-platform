namespace ODC.Platform.Infrastructure.Identity.SignIn;

/// <summary>
/// Lifetime of a sign-in, enforced by its refresh token family (section <c>Authentication:Session</c>). The defaults
/// follow NIST SP 800-63B-4 for AAL2 (password + authenticator app), and the absolute lifetime even its AAL3 limit.
/// </summary>
public sealed class SessionLifetimeOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Authentication:Session";

    /// <summary>
    /// Gets or sets how long a sign-in survives without the person's activity — the pointer and the keyboard, as the client
    /// reports them; requests an open page sends by itself do not count. NIST SP 800-63B-4, AAL2: "SHOULD be no more than
    /// 1 hour", the most the start accepts outside Development.
    /// </summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Gets or sets the absolute lifetime of a sign-in: after it the user signs in again even when active (NIST SP
    /// 800-63B-4: AAL2 at most 24 hours — the most the start accepts outside Development —, AAL3 at most 12 hours).
    /// </summary>
    public TimeSpan AbsoluteLifetime { get; set; } = TimeSpan.FromHours(12);

    /// <summary>
    /// Gets or sets how long after the first sign-in on a device new to the account a sign-in there ends no other one of an
    /// earlier device (<see cref="Tokens.FreshSignIns"/>); zero lets every sign-in end every other one.
    /// </summary>
    public TimeSpan FreshDevicePeriod { get; set; } = TimeSpan.FromHours(24);
}
