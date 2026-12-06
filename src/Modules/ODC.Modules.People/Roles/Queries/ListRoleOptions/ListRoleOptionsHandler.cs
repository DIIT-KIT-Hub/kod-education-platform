using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.People.Roles.Queries.ListRoleOptions;

/// <summary>
/// Reads the roles.
/// </summary>
/// <param name="db">The database context.</param>
internal sealed class ListRoleOptionsHandler(MasterDbContext db) : IRequestHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOption>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<RoleOption>> HandleAsync(ListRoleOptionsQuery request, CancellationToken cancellationToken)
        => await db.Roles
            .AsNoTracking()
            .OrderByDescending(static r => r.IsSystem)
            .ThenBy(static r => r.CreatedAt)
            .Select(static r => new RoleOption(r.Id, r.Code, StoredText.Display(r.Name)))
            .ToListAsync(cancellationToken);
}
