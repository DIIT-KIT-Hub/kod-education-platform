using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.SearchContractPeople;

/// <summary>
/// Finds the people; a guest finds nobody.
/// </summary>
/// <param name="contracts">Who may be responsible.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="directory">The positions of people.</param>
internal sealed class SearchContractPeopleHandler(ContractDesk contracts, DocumentVisibility visibility, PositionDirectory directory) : IRequestHandler<SearchContractPeopleQuery, IReadOnlyList<UserLookupItemDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UserLookupItemDto>> HandleAsync(SearchContractPeopleQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return visibility.IsGuest
            ? []
            : await StaffSearch.FindAsync(directory, await contracts.GetPossibleKeepersAsync(cancellationToken), request.Term, cancellationToken);
    }
}
