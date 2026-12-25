using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;

namespace ODC.Modules.Documents.Registration.Queries.GetIncomingOptions;

/// <summary>
/// Reads the units of the registrar and the journals that take their documents.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (which units are organizations).</param>
/// <param name="desk">Whose documents the user registers.</param>
internal sealed class GetIncomingOptionsHandler(OrganizationDbContext db, Catalog catalog, RegistrationDesk desk) : IRequestHandler<GetIncomingOptionsQuery, IncomingOptionsDto>
{
    /// <inheritdoc />
    public async Task<IncomingOptionsDto> HandleAsync(GetIncomingOptionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var scope = await desk.GetScopeAsync(cancellationToken);
        var offered = await desk.ListUnitsAsync(scope.Contains, cancellationToken);
        if (offered.Count == 0)
        {
            return new IncomingOptionsDto([], []);
        }

        var hierarchy = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
        var journals = await db.RegistrationJournals.AsNoTracking()
            .Include(static j => j.Units)
            .Where(static j => j.IsActive && j.Flow == DocumentFlow.Incoming)
            .OrderBy(static j => j.SortOrder)
            .ThenBy(static j => j.Name)
            .ToListAsync(cancellationToken);
        var taking = new List<IncomingJournalDto>(journals.Count);
        foreach (var journal in journals)
        {
            var limits = journal.Units.Count == 0 ? null : hierarchy.WithDescendants(journal.Units.Select(static u => u.UnitId));
            var accepted = offered.Where(u => limits is null || limits.Contains(u.Id)).Select(static u => u.Id).ToList();
            if (accepted.Count > 0)
            {
                taking.Add(new IncomingJournalDto(journal.Id, RegistrationJournalNames.Display(journal.Name, journal.IsBuiltIn), accepted));
            }
        }

        return new IncomingOptionsDto(offered, taking);
    }
}
