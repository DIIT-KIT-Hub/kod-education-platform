using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Auth.Activation.Options;

/// <summary>
/// Limits of account activation (section <c>Authentication:Activation</c>). The defaults follow OWASP (single use,
/// short life, throttled guessing) and NIST SP 800-63B-4 for codes sent to an address of record (at least six random
/// digits). Every value is checked at the start (data annotations and <see cref="ActivationSettings"/>, review R1-T05).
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
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan CodeLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets how long the owner has to choose the password after entering the right code.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan PasswordStepLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets or sets how many wrong codes end a browser's request (a new one must be requested). A request of another
    /// browser counts its own, so a stranger never uses up the attempts of the browser that asked for the code.
    /// </summary>
    [Range(1, 100)]
    public int MaxFailedAttempts { get; set; } = 5;

    /// <summary>
    /// Gets or sets the wrong codes of one account over all its code requests that pause it
    /// (<see cref="FirstAccountPause"/>, growing): with six digits a guess succeeds with a chance of about 1.5·10⁻⁵ per
    /// pause, and a stranger who types wrong codes only delays the owner.
    /// </summary>
    [Range(1, 1000)]
    public int MaxFailedAttemptsPerAccount { get; set; } = 15;

    /// <summary>
    /// Gets or sets the wrong codes of one account since its last invitation after which it is sent only long codes
    /// (12 letters, 60 bits) and pauses no more, until a new invitation, a password reset or the activation (review
    /// R1-T02: without a ceiling the pauses would allow a few guesses a day forever; review R1-N01: a ceiling that blocked
    /// the account until an administrator let anyone who knows the address lock the owner out). With the defaults a
    /// six-digit guess succeeds with a chance of at most 6·10⁻⁵ per invitation, and a long code is never guessed.
    /// </summary>
    [Range(1, 100_000)]
    public int MaxFailedAttemptsInTotal { get; set; } = 60;

    /// <summary>
    /// Gets or sets the first pause of an account whose codes were guessed too often (twice as long each time).
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "365.00:00:00")]
    public TimeSpan FirstAccountPause { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets or sets the longest pause of an account whose codes were guessed too often.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "365.00:00:00")]
    public TimeSpan LongestAccountPause { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Gets or sets the pause between two codes for one address (whichever network asks: within it every browser gets a
    /// request that follows the code already sent, so the owner always has the newest code in the mailbox).
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "1.00:00:00")]
    public TimeSpan ResendInterval { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Gets or sets how many codes one client network (an IPv4 address or an IPv6 /64) can request for one address per
    /// hour (review R1-N01: a stranger who uses up the codes of their own network never keeps the owner, elsewhere, from
    /// getting one).
    /// </summary>
    [Range(1, 1000)]
    public int MaxCodesPerHour { get; set; } = 5;

    /// <summary>
    /// Gets or sets how many codes one address can request per hour from every network together: the ceiling that keeps
    /// the mailbox from being flooded. It must stay above <see cref="MaxCodesPerHour"/>, so one network never reaches it.
    /// </summary>
    [Range(2, 10_000)]
    public int MaxCodesPerAddressPerHour { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many browsers of one client network other than the one that asked for the code may start an
    /// activation of one address per hour while a code waits to be entered (each gets a request of its own with attempts
    /// of its own that the e-mailed code opens, reviews R1-N01 and R1-Q04): past it the answer is the same as for too many
    /// codes, for every address alike.
    /// </summary>
    [Range(1, 10_000)]
    public int MaxOtherBrowsersPerHour { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many such requests of other browsers one address gets per hour from every network together (it
    /// bounds the rows an address can add). It must stay above <see cref="MaxOtherBrowsersPerHour"/>, so one network never
    /// reaches it.
    /// </summary>
    [Range(2, 100_000)]
    public int MaxOtherBrowsersPerAddressPerHour { get; set; } = 100;

    /// <summary>
    /// Gets or sets the shortest time a code request takes, so a request for an existing account (which writes and sends
    /// more) cannot be told apart by its duration.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:00:10")]
    public TimeSpan MinimumRequestDuration { get; set; } = TimeSpan.FromMilliseconds(500);
}
