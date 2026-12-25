namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContractTotals;

/// <summary>
/// The contracts of one currency among those the filters leave.
/// </summary>
/// <param name="Currency">The currency.</param>
/// <param name="Amount">The sum of their amounts.</param>
/// <param name="Count">How many there are.</param>
public sealed record ContractTotalDto(string Currency, decimal Amount, int Count);
