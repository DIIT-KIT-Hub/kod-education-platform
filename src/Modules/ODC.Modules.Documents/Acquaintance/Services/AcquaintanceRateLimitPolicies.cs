namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// The names of the rate limit policies of the acquaintance.
/// </summary>
internal static class AcquaintanceRateLimitPolicies
{
    /// <summary>
    /// Starting, extending, reminding of and closing rounds.
    /// </summary>
    public const string Acquaintance = "document-acquaintance";
}
