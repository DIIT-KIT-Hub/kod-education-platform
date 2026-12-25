using ODC.Modules.Documents.Documents.Contracts.Options;

namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// The names of the rate limit policies of the contracts.
/// </summary>
internal static class ContractRateLimitPolicies
{
    /// <summary>
    /// The changes of contracts: at most <see cref="ContractRateLimitOptions.ContractChanges"/> per person in an hour.
    /// </summary>
    public const string ContractChanges = "contract-changes";
}
