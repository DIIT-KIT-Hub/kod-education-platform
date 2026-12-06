namespace ODC.Modules.Identity.Auth.Activation.Options;

/// <summary>
/// Limits of account activation (section <c>Authentication:Activation</c>). The defaults follow OWASP (single use,
/// short life, throttled guessing) and NIST SP 800-63B-4 for codes sent to an address of record (at least six random
/// digits).
/// </summary>
public sealed class ActivationOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Authentication:Activation";

    /// <summary>
    /// Gets or sets how long a code can be entered.
    /// </summary>
    public TimeSpan CodeLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets how long the owner has to choose the password after entering the right code.
    /// </summary>
    public TimeSpan PasswordStepLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets or sets how many wrong codes end a code (a new one must be requested).
    /// </summary>
    public int MaxFailedAttempts { get; set; } = 5;

    /// <summary>
    /// Gets or sets the wrong codes of one account over all its code requests that pause it
    /// (<see cref="FirstAccountPause"/>, growing): with six digits a guess succeeds with a chance of about 1.5·10⁻⁵ per
    /// pause, and a stranger who types wrong codes only delays the owner.
    /// </summary>
    public int MaxFailedAttemptsPerAccount { get; set; } = 15;

    /// <summary>
    /// Gets or sets the first pause of an account whose codes were guessed too often (twice as long each time).
    /// </summary>
    public TimeSpan FirstAccountPause { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets or sets the longest pause of an account whose codes were guessed too often.
    /// </summary>
    public TimeSpan LongestAccountPause { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Gets or sets the pause between two codes for one address.
    /// </summary>
    public TimeSpan ResendInterval { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Gets or sets how many codes one address can request per hour.
    /// </summary>
    public int MaxCodesPerHour { get; set; } = 5;

    /// <summary>
    /// Gets or sets the shortest time a code request takes, so a request for an existing account (which writes and sends
    /// more) cannot be told apart by its duration.
    /// </summary>
    public TimeSpan MinimumRequestDuration { get; set; } = TimeSpan.FromMilliseconds(500);
}
