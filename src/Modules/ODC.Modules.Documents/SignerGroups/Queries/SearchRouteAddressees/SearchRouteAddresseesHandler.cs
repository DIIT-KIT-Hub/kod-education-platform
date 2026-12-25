using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.SignerGroups.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;

namespace ODC.Modules.Documents.SignerGroups.Queries.SearchRouteAddressees;

/// <summary>
/// Finds the addressees by every word of the text, in the names shown (the role and the unit of a position together).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
/// <param name="organization">Why the user acts in the organization: its structure is nothing a guest asks about.</param>
internal sealed class SearchRouteAddresseesHandler(OrganizationDbContext db, Catalog catalog, OrganizationContext organization)
    : IRequestHandler<SearchRouteAddresseesQuery, IReadOnlyList<RouteAddresseeDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<RouteAddresseeDto>> HandleAsync(SearchRouteAddresseesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var words = AddresseeSearch.WordsOf(request.Term);
        return organization.Access == OrganizationAccess.Guest || words.Length == 0
            ? []
            : await AddresseeSearch.FindAsync(db, catalog, words, cancellationToken);
    }
}
