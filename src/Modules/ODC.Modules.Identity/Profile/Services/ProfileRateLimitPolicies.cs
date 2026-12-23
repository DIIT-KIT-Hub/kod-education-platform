using ODC.Modules.Identity.Profile.Options;

namespace ODC.Modules.Identity.Profile.Services;

/// <summary>
/// The names of the rate limit policies of the profile.
/// </summary>
internal static class ProfileRateLimitPolicies
{
    /// <summary>
    /// The codes that confirm a changed address: one person asks for at most
    /// <see cref="ProfileRateLimitOptions.EmailConfirmations"/> an hour, since every one is an e-mail.
    /// </summary>
    public const string EmailConfirmations = "email-confirmations";
}
