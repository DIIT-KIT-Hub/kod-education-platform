using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Names what a list was filtered by, for the facts of its file. An identifier comes from the request, so it alone reveals
/// no name: only a list that found something under it names the person, the unit, the counterparty or the case.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="hasFound">Whether the list found anything.</param>
internal sealed class FilterNames(OrganizationDbContext db, bool hasFound)
{
    /// <summary>
    /// The name of a type of documents: whoever sees documents reads the list of the types.
    /// </summary>
    /// <param name="id">The type.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name, or <see langword="null"/> without a filter.</returns>
    public Task<string?> OfTypeAsync(Guid? id, CancellationToken cancellationToken) => FindAsync(
        id,
        async type => await db.DocumentTypes.AsNoTracking().Where(t => t.Id == type).Select(static t => new { t.Name, t.IsBuiltIn }).FirstOrDefaultAsync(cancellationToken) is { } found
            ? DocumentTypeNames.Display(found.Name, found.IsBuiltIn)
            : null);

    /// <summary>
    /// The name of a unit.
    /// </summary>
    /// <param name="id">The unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name, or <see langword="null"/> without a filter.</returns>
    public Task<string?> OfUnitAsync(Guid? id, CancellationToken cancellationToken)
        => FindAsync(id, unit => db.OrganizationUnits.AsNoTracking().Where(u => u.Id == unit).Select(static u => u.Name).FirstOrDefaultAsync(cancellationToken));

    /// <summary>
    /// The name of a person.
    /// </summary>
    /// <param name="id">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name, or <see langword="null"/> without a filter.</returns>
    public Task<string?> OfPersonAsync(Guid? id, CancellationToken cancellationToken)
        => FindAsync(id, person => db.Members.AsNoTracking().Where(m => m.Id == person).Select(static m => m.LastName + " " + m.FirstName).FirstOrDefaultAsync(cancellationToken));

    /// <summary>
    /// The name of a counterparty.
    /// </summary>
    /// <param name="id">The counterparty.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name, or <see langword="null"/> without a filter.</returns>
    public Task<string?> OfCounterpartyAsync(Guid? id, CancellationToken cancellationToken)
        => FindAsync(id, counterparty => db.Counterparties.AsNoTracking().Where(c => c.Id == counterparty).Select(static c => c.Name).FirstOrDefaultAsync(cancellationToken));

    /// <summary>
    /// The index and the year of a case.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name, or <see langword="null"/> without a filter.</returns>
    public Task<string?> OfCaseFileAsync(Guid? id, CancellationToken cancellationToken) => FindAsync(
        id,
        async file => await db.CaseFiles.AsNoTracking().Where(c => c.Id == file).Select(static c => new { c.Index, c.Year }).FirstOrDefaultAsync(cancellationToken) is { } found
            ? $"{found.Index} ({found.Year})"
            : null);

    /// <summary>
    /// Finds a name, or says only that a filter was chosen.
    /// </summary>
    /// <param name="id">The filter.</param>
    /// <param name="read">Reads the name.</param>
    /// <returns>The name, or <see langword="null"/> without a filter.</returns>
    private async Task<string?> FindAsync(Guid? id, Func<Guid, Task<string?>> read)
    {
        if (id is not { } key)
        {
            return null;
        }

        return (hasFound ? await read(key) : null) ?? Texts.T("обрано");
    }
}
