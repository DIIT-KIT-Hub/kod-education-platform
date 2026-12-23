namespace ODC.Platform.Security;

/// <summary>
/// The names of the rate limit policies the host and several modules share: an endpoint names its policy
/// (<c>RequireRateLimiting</c>), registered under the same name with the limits of the settings — by the host
/// <see cref="PeopleSearch"/> and <see cref="ExpensiveReads"/>, by the module Identity <see cref="Activation"/>, which the
/// host's general limits count for the wider networks too. A policy of one module is named in that module.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>
    /// The requests for an activation code: at most <see cref="RateLimitOptions.Activation"/> per client address in ten
    /// minutes.
    /// </summary>
    public const string Activation = "activation";

    /// <summary>
    /// The reads that cost the most (exports, the audit log): at most <see cref="RateLimitOptions.ExpensiveReads"/> per person
    /// in a minute, two at the same time.
    /// </summary>
    public const string ExpensiveReads = "expensive-reads";

    /// <summary>
    /// The people pickers that reach other organizations: at most <see cref="RateLimitOptions.PeopleSearch"/> searches per
    /// person in a minute.
    /// </summary>
    public const string PeopleSearch = "people-search";
}
