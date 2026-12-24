using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// Tells who can help a document whose step nobody can act on: its author, and those who manage the documents of its
/// organization and see them.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs.</param>
internal sealed class RouteFacts(OrganizationDbContext db, Catalog catalog) : IRouteFacts
{
    /// <inheritdoc />
    public async Task<DocumentUnfilledFactsDto?> GetUnfilledAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking()
            .Where(d => d.Id == documentId && d.Status == DocumentStatus.InSigning && d.Addresses.Any(static a => a.UnfilledSince != null && a.ResolvedAt == null))
            .Select(static d => new { d.RegistrationNumber, d.Title, d.AuthorId, d.OrganizationUnitId })
            .FirstOrDefaultAsync(cancellationToken);
        if (document is null)
        {
            return null;
        }

        var managing = await catalog.GetRoleIdsGrantingAsync(Permissions.Documents.Manage, cancellationToken);
        var hierarchy = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
        var managers = await db.GetMemberIdsWithAsync(catalog, Permissions.Documents.Manage, cancellationToken);
        var everything = await db.GetMemberIdsWithAsync(catalog, Permissions.Documents.ViewAll, cancellationToken);
        var organization = await db.GetMemberIdsWithAsync(catalog, Permissions.Documents.ViewOrganization, cancellationToken);
        var seeing = managers.Intersect(everything.Union(organization)).ToList();
        var positions = await db.Members.AsNoTracking()
            .Where(m => seeing.Contains(m.Id))
            .SelectMany(static m => m.Positions, static (m, p) => new { m.Id, p.OrganizationUnitId, p.RoleId })
            .ToListAsync(cancellationToken);

        // The permission counts where a position grants it (audit finding TEN-07).
        var people = positions
            .Where(p => managing.Contains(p.RoleId) && hierarchy.OrganizationsOf([p.OrganizationUnitId]).Contains(document.OrganizationUnitId))
            .Select(static p => p.Id)
            .ToHashSet();
        if (await db.Members.AsNoTracking().AnyAsync(m => m.Id == document.AuthorId && m.IsActive && m.Positions.Any(), cancellationToken))
        {
            people.Add(document.AuthorId);
        }

        return new DocumentUnfilledFactsDto(document.RegistrationNumber, document.Title, [.. people]);
    }
}
