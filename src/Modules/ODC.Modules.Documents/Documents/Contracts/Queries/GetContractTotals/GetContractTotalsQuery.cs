using ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContractTotals;

/// <summary>
/// The sums of the contracts the filters of the register leave, by currency. Not for guests.
/// </summary>
/// <param name="Filter">The filters; the sorting and the paging do not matter.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetContractTotalsQuery(ListContractsQuery Filter) : IQuery<Result<IReadOnlyList<ContractTotalDto>>>;
