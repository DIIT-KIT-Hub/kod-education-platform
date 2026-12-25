using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContractTotals;

/// <summary>
/// Sums the contracts in the database: only the rows the user sees count.
/// </summary>
/// <param name="register">The filters.</param>
internal sealed class GetContractTotalsHandler(ContractRegister register) : IRequestHandler<GetContractTotalsQuery, Result<IReadOnlyList<ContractTotalDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ContractTotalDto>>> HandleAsync(GetContractTotalsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await register.FindAsync(request.Filter, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var totals = await found.Value
            .Where(static t => t.Amount != null && t.Currency != null)
            .GroupBy(static t => t.Currency!)
            .Select(static g => new { Currency = g.Key, Amount = g.Sum(static t => t.Amount!.Value), Count = g.Count() })
            .OrderByDescending(static t => t.Count)
            .ThenBy(static t => t.Currency)
            .ToListAsync(cancellationToken);
        return Result<IReadOnlyList<ContractTotalDto>>.Success(totals.ConvertAll(static t => new ContractTotalDto(t.Currency, t.Amount, t.Count)));
    }
}
