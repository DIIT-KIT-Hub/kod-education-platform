using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles;

/// <summary>
/// The roles for select inputs (system roles first). Sent by the user administration (position editor, import).
/// </summary>
public static class ListRoleOptions
{
    /// <summary>
    /// The request.
    /// </summary>
    [RequirePermission(Permissions.Users.View, Permissions.Users.Import)]
    public sealed record Query : IQuery<IReadOnlyList<RoleOption>>;

    /// <summary>
    /// Reads the roles.
    /// </summary>
    /// <param name="db">The database context.</param>
    internal sealed class Handler(MasterDbContext db) : IRequestHandler<Query, IReadOnlyList<RoleOption>>
    {
        /// <inheritdoc />
        public async Task<IReadOnlyList<RoleOption>> HandleAsync(Query request, CancellationToken cancellationToken)
            => await db.Roles
                .AsNoTracking()
                .OrderByDescending(static r => r.IsSystem)
                .ThenBy(static r => r.CreatedAt)
                .Select(static r => new RoleOption(r.Id, r.Code, StoredText.Display(r.Name)))
                .ToListAsync(cancellationToken);
    }
}
