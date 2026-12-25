using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.SignerGroups.Queries.SearchGroupPeople;

/// <summary>
/// Finds the people.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="directory">The positions of people.</param>
internal sealed class SearchGroupPeopleHandler(OrganizationDbContext db, PositionDirectory directory) : IRequestHandler<SearchGroupPeopleQuery, IReadOnlyList<UserLookupItemDto>>
{
    /// <inheritdoc />
    public Task<IReadOnlyList<UserLookupItemDto>> HandleAsync(SearchGroupPeopleQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return StaffSearch.FindAsync(directory, db.Members.AsNoTracking().Where(static m => m.IsActive && m.Positions.Any()), request.Term, cancellationToken);
    }
}
