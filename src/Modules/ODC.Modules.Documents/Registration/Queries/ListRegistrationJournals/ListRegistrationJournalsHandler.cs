using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Registration.Queries.ListRegistrationJournals;

/// <summary>
/// Reads the journals with how many documents each holds.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Whose books the user reads.</param>
internal sealed class ListRegistrationJournalsHandler(OrganizationDbContext db, ICurrentUser currentUser, RegistrationJournalDesk desk)
    : IRequestHandler<ListRegistrationJournalsQuery, IReadOnlyList<RegistrationJournalDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistrationJournalDto>> HandleAsync(ListRegistrationJournalsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var readable = await desk.GetReadableAsync(cancellationToken);
        var keepsJournals = currentUser.Has(Permissions.Documents.ManageJournals);
        var kept = keepsJournals || currentUser.Has(Permissions.Documents.ManageTypes)
            ? await db.RegistrationJournals.AsNoTracking()
                .Include(static j => j.Units)
                .OrderBy(static j => j.SortOrder)
                .ThenBy(static j => j.Name)
                .Select(static j => new { Journal = j, Version = EF.Property<uint>(j, Revisions.Version) })
                .ToListAsync(cancellationToken)
            : null;
        var journals = kept?.ConvertAll(static row => row.Journal) ?? readable;
        var versions = keepsJournals && kept is not null ? kept.ToDictionary(static row => row.Journal.Id, static row => Revisions.Of(row.Version)) : [];
        var books = readable.Select(static j => j.Id).ToHashSet();
        var counts = await db.DocumentRegistrations.AsNoTracking()
            .GroupBy(static r => r.JournalId)
            .Select(static g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(static g => g.Key, static g => g.Count, cancellationToken);
        var named = keepsJournals
            ? await db.DocumentTypes.AsNoTracking().Where(static t => t.JournalId != null).Select(static t => t.JournalId!.Value).Distinct().ToListAsync(cancellationToken)
            : [];
        return journals.ConvertAll(j => new RegistrationJournalDto(
            j.Id,
            j.Code,
            RegistrationJournalNames.Display(j.Name, j.IsBuiltIn),
            j.Flow,
            j.IndexTemplate,
            j.SortOrder,
            j.IsActive,
            j.IsBuiltIn,
            [.. j.Units.Select(static u => u.UnitId)],
            books.Contains(j.Id),
            keepsJournals && !j.IsBuiltIn && !counts.ContainsKey(j.Id) && !named.Contains(j.Id),
            counts.GetValueOrDefault(j.Id),
            versions.GetValueOrDefault(j.Id)));
    }
}
