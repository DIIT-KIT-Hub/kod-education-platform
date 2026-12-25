using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;

/// <summary>
/// Pages the contracts <see cref="ContractRegister"/> finds.
/// </summary>
/// <param name="register">The filters and the sorting.</param>
internal sealed class ListContractsHandler(ContractRegister register) : IRequestHandler<ListContractsQuery, Result<PagedResult<ContractListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<ContractListItemDto>>> HandleAsync(ListContractsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await register.FindAsync(request, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var total = await found.Value.CountAsync(cancellationToken);
        if (total == 0)
        {
            return PagedResult<ContractListItemDto>.Empty(request);
        }

        // Beyond the end the last page is shown, like in every list.
        var size = request.CurrentPageSize;
        var page = Math.Min(request.CurrentPage, (int)Math.Ceiling(total / (double)size));
        var rows = ContractRegister.Sort(found.Value, request).Skip((page - 1) * size).Take(size);
        return new PagedResult<ContractListItemDto>(await register.ReadRowsAsync(rows, cancellationToken), page, size, total);
    }
}
