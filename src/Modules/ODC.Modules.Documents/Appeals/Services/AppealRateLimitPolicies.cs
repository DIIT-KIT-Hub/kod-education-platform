namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// The names of the rate limit policies of the citizens' appeals.
/// </summary>
internal static class AppealRateLimitPolicies
{
    /// <summary>
    /// Registering and changing appeals.
    /// </summary>
    public const string Appeals = "appeals";

    /// <summary>
    /// Searching the appeals.
    /// </summary>
    public const string Searches = "appeal-searches";
}
