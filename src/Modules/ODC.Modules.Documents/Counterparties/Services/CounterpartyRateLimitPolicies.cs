using ODC.Modules.Documents.Counterparties.Options;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// The names of the rate limit policies of the directory of counterparties.
/// </summary>
internal static class CounterpartyRateLimitPolicies
{
    /// <summary>
    /// The changes: at most <see cref="CounterpartyRateLimitOptions.Counterparties"/> per person in an hour.
    /// </summary>
    public const string Counterparties = "counterparties";
}
