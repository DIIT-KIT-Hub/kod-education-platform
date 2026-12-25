using ODC.Modules.Documents.Documents.Annulment.Options;

namespace ODC.Modules.Documents.Documents.Annulment.Services;

/// <summary>
/// The names of the rate limit policies of the annulment.
/// </summary>
internal static class AnnulmentRateLimitPolicies
{
    /// <summary>
    /// The annulments begun: at most <see cref="AnnulmentRateLimitOptions.DocumentAnnulments"/> per person in an hour.
    /// </summary>
    public const string DocumentAnnulments = "document-annulments";
}
