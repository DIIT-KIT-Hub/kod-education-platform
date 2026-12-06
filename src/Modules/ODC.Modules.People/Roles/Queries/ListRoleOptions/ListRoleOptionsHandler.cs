using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Roles.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.People.Roles.Queries.ListRoleOptions;

/// <summary>
/// Reads the roles.
/// </summary>
/// <param name="db">The database context.</param>
internal sealed class ListRoleOptionsHandler(MasterDbContext db) : IRequestHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<RoleOptionDto>> HandleAsync(ListRoleOptionsQuery request, CancellationToken cancellationToken)
        => await db.Roles
            .AsNoTracking()
            .OrderByDescending(static r => r.IsSystem)
            .ThenBy(static r => r.CreatedAt)
            .Select(static r => new RoleOptionDto(r.Id, r.Code, StoredText.Display(r.Name)))
            .ToListAsync(cancellationToken);
}
