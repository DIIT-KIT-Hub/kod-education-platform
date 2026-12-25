using ODC.Modules.Documents.CaseFiles.Options;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The names of the rate limit policies of <see cref="CaseFileRateLimitOptions"/>.
/// </summary>
internal static class CaseFileRateLimitPolicies
{
    /// <summary>
    /// The changes of the nomenclature and of the cases.
    /// </summary>
    public const string CaseFiles = "case-files";

    /// <summary>
    /// The documents filed into cases.
    /// </summary>
    public const string DocumentFilings = "document-filings";

    /// <summary>
    /// The steps of the acts of destruction.
    /// </summary>
    public const string DestructionActs = "destruction-acts";
}
