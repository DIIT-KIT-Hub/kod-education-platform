using ODC.Modules.Documents.Substitution.Options;

namespace ODC.Modules.Documents.Substitution.Services;

/// <summary>
/// The names of the rate limit policies of <see cref="SubstitutionRateLimitOptions"/>.
/// </summary>
internal static class SubstitutionRateLimitPolicies
{
    /// <summary>
    /// The absences recorded and ended.
    /// </summary>
    public const string MemberAbsences = "member-absences";

    /// <summary>
    /// The changes of the groups of signers.
    /// </summary>
    public const string SignerGroups = "signer-groups";

    /// <summary>
    /// The replacements of an executor.
    /// </summary>
    public const string DocumentReassignments = "document-reassignments";
}
