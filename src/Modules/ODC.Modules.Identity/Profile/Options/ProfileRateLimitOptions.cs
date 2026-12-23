using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Profile.Options;

/// <summary>
/// The rate limits of the profile, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class ProfileRateLimitOptions
{
    /// <summary>
    /// Gets or sets the codes that confirm a changed address of one's own account (review R1-X01) per person in an hour:
    /// each is an e-mail, and the owner needs one or two.
    /// </summary>
    [Range(1, 10_000)]
    public int EmailConfirmations { get; set; } = 5;
}
