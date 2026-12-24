namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The names of the rate limit policies of the documents.
/// </summary>
internal static class DocumentRateLimitPolicies
{
    /// <summary>
    /// The signatures of documents: one person has one signature under way (more answer 429 before their upload is
    /// read).
    /// </summary>
    public const string DocumentSignatures = "document-signatures";

    /// <summary>
    /// The decisions made without a signature: one person has one under way.
    /// </summary>
    public const string DocumentDecisions = "document-decisions";
}
