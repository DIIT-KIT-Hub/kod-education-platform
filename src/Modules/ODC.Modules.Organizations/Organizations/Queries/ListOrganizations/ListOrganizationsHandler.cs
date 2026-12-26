using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Queries.ListOrganizations;

/// <summary>
/// Reads the registry (up to a hundred organizations: no paging).
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="schema">The schema the databases must have.</param>
internal sealed class ListOrganizationsHandler(MasterDbContext db, OrganizationSchema schema) : IRequestHandler<ListOrganizationsQuery, Result<List<OrganizationListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<List<OrganizationListItemDto>>> HandleAsync(ListOrganizationsQuery request, CancellationToken cancellationToken)
    {
        var organizations = await db.Organizations.AsNoTracking().OrderBy(static o => o.CreatedAt).ThenBy(static o => o.Code).ToListAsync(cancellationToken);
        var members = await db.Memberships.AsNoTracking()
            .GroupBy(static m => m.OrganizationId)
            .Select(static g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(static g => g.Key, static g => g.Count, cancellationToken);
        return organizations
            .Select(o => new OrganizationListItemDto(
                o.Id,
                o.Code,
                o.Name,
                o.ShortName,
                o.State,
                o.CreationStep,
                o.DeleteAfter,
                o.DeletionFailedAt,
                o.DatabaseName,
                o.SchemaVersion,
                schema.IsCurrent(o),
                o.MigratedAt,
                o.CreatedAt,
                members.GetValueOrDefault(o.Id),
                o.OwnerPassword is not null))
            .ToList();
    }
}
