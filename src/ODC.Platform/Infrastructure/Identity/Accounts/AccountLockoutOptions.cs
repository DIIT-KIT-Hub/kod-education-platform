using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// The lockout after wrong second-factor codes and wrong current passwords (section <c>Authentication:Lockout</c>,
/// review R1-V03): past the threshold every further lock lasts twice as long as the one before, up to
/// <see cref="LongestLockout"/>, and the owner is told by e-mail at most once per <see cref="NoticeInterval"/>.
/// </summary>
public sealed class AccountLockoutOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Authentication:Lockout";

    /// <summary>
    /// Gets or sets the longest lock: the first one (15 minutes) doubles with every failure past the threshold until it
    /// reaches this.
    /// </summary>
    [Range(typeof(TimeSpan), "00:15:00", "30.00:00:00")]
    public TimeSpan LongestLockout { get; set; } = TimeSpan.FromDays(1);

    /// <summary>
    /// Gets or sets how often at most the owner is told by e-mail that wrong codes locked the account: a notice per lock,
    /// but no more often than this.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "7.00:00:00")]
    public TimeSpan NoticeInterval { get; set; } = TimeSpan.FromHours(1);
}
