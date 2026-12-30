using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.SignerGroups.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;

namespace ODC.Modules.Documents.SignerGroups.Queries.ListSignerGroups;

/// <summary>
/// Reads the groups.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="directory">The positions of people.</param>
internal sealed class ListSignerGroupsHandler(OrganizationDbContext db, PositionDirectory directory) : IRequestHandler<ListSignerGroupsQuery, IReadOnlyList<SignerGroupDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<SignerGroupDto>> HandleAsync(ListSignerGroupsQuery request, CancellationToken cancellationToken)
    {
        var groups = await db.SignerGroups.AsNoTracking()
            .Include(static g => g.Members)
            .OrderBy(static g => g.Name)
            .Select(static g => new { Group = g, Version = EF.Property<uint>(g, Revisions.Version) })
            .ToListAsync(cancellationToken);
        var ids = groups.SelectMany(static g => g.Group.Members).Select(static m => m.UserId).Distinct().ToList();
        var people = (await directory.FindAsync(db.Members.Where(m => ids.Contains(m.Id)), cancellationToken)).ToDictionary(static p => p.Id);
        return groups.ConvertAll(row => new SignerGroupDto(
            row.Group.Id,
            row.Group.Name,
            [.. row.Group.Members.Where(m => people.ContainsKey(m.UserId)).Select(m => people[m.UserId]).OrderBy(static p => p.FullName, StringComparer.CurrentCulture)],
            Revisions.Of(row.Version)));
    }
}
