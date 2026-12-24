using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Modules.Integrations.ApiKeys.Persistence;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.Integrations.ApiKeys.Queries.ListApiKeys;

/// <summary>
/// Reads the current user's keys.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="lists">Reads the lists.</param>
internal sealed class ListApiKeysHandler(MasterDbContext db, ICurrentUser currentUser, ApiKeyLists lists) : IRequestHandler<ListApiKeysQuery, IReadOnlyList<ApiKeyDto>>
{
    /// <inheritdoc />
    public Task<IReadOnlyList<ApiKeyDto>> HandleAsync(ListApiKeysQuery request, CancellationToken cancellationToken)
        => lists.ReadAsync(db.ApiKeys.Where(k => k.UserId == currentUser.Id), cancellationToken);
}
