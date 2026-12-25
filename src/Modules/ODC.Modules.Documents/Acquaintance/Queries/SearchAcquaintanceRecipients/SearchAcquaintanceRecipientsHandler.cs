using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.SignerGroups.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;

namespace ODC.Modules.Documents.Acquaintance.Queries.SearchAcquaintanceRecipients;

/// <summary>
/// Searches the units by their names, the groups and positions like a route does, and the people who work here.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
/// <param name="directory">The positions of people.</param>
/// <param name="organization">How the person works here: a guest is told of nobody.</param>
internal sealed class SearchAcquaintanceRecipientsHandler(OrganizationDbContext db, Catalog catalog, PositionDirectory directory, OrganizationContext organization)
    : IRequestHandler<SearchAcquaintanceRecipientsQuery, IReadOnlyList<RecipientOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<RecipientOptionDto>> HandleAsync(SearchAcquaintanceRecipientsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var words = AddresseeSearch.WordsOf(request.Term);
        if (organization.Access == OrganizationAccess.Guest || words.Length == 0)
        {
            return [];
        }

        var units = await db.OrganizationUnits.AsNoTracking()
            .Where(static u => u.IsActive)
            .OrderBy(static u => u.Name)
            .Select(static u => new { u.Id, u.Name })
            .ToListAsync(cancellationToken);
        var found = units
            .Where(u => AddresseeSearch.Matches(u.Name, words))
            .Take(AddresseeSearch.MaxOfKind)
            .Select(static u => new RecipientOptionDto(AcquaintanceSourceKind.Unit, u.Id, null, u.Name, null))
            .ToList();
        foreach (var addressee in await AddresseeSearch.FindAsync(db, catalog, words, cancellationToken))
        {
            var kind = addressee.Kind == RouteSourceKind.Group ? AcquaintanceSourceKind.Group : AcquaintanceSourceKind.Position;
            found.Add(new RecipientOptionDto(kind, addressee.SourceId, addressee.RoleId, addressee.Name, null));
        }

        var staff = db.Members.AsNoTracking().Where(static m => m.IsActive && m.Positions.Any());
        var people = await StaffSearch.FindAsync(directory, staff, request.Term, cancellationToken);
        found.AddRange(people.Select(static p => new RecipientOptionDto(AcquaintanceSourceKind.Person, p.Id, null, p.FullName, p.Position)));
        return found;
    }
}
