using ODC.Modules.People.Users.Options;

namespace ODC.Modules.People.Users.Services;

/// <summary>
/// The names of the rate limit policies of the user administration.
/// </summary>
internal static class UserRateLimitPolicies
{
    /// <summary>
    /// The import of people: one person imports (or tries a file) at most <see cref="UserRateLimitOptions.UserImports"/> times
    /// an hour (review R2-Q01).
    /// </summary>
    public const string UserImports = "user-imports";
}
