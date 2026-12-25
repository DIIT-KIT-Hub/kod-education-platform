using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Modules.Documents.Packs.Persistence;
using ODC.Modules.Documents.Packs.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Packs.Queries.ListDocumentPacks;

/// <summary>
/// Joins the packs with the installations.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="planner">The plans of the packs (the day of the clock).</param>
internal sealed class ListDocumentPacksHandler(OrganizationDbContext db, DocumentPackPlanner planner) : IRequestHandler<ListDocumentPacksQuery, IReadOnlyList<DocumentPackDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentPackDto>> HandleAsync(ListDocumentPacksQuery request, CancellationToken cancellationToken)
    {
        var members = db.Members;
        var installed = await db.InstalledDocumentPacks.AsNoTracking()
            .OrderByDescending(static p => p.InstalledAt)
            .Select(p => new { p.PackId, p.PackVersion, p.InstalledAt, By = members.Where(m => m.Id == p.InstalledById).Select(static m => m.LastName + " " + m.FirstName).First() })
            .ToListAsync(cancellationToken);
        return DocumentPacks.On(planner.Today).ToList().ConvertAll(pack =>
        {
            var latest = installed.Find(p => p.PackId == pack.Id);
            return new DocumentPackDto(
                pack.Id,
                pack.Version,
                DocumentPackTexts.Display(pack.Name),
                DocumentPackTexts.Display(pack.Description),
                [.. pack.Types.Select(static t => DocumentPackTexts.Display(t.Name))],
                latest is null ? null : new DocumentPackInstallationInfoDto(latest.InstalledAt, latest.By, latest.PackVersion));
        });
    }
}
