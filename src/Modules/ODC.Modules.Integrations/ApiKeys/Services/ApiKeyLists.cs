using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// Reads lists of API keys.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="registry">The registry of organizations.</param>
internal sealed class ApiKeyLists(MasterDbContext db, OrganizationRegistry registry)
{
    /// <summary>
    /// Reads the chosen keys, newest first, those that work before the ended ones.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What a list shows of them.</returns>
    public async Task<IReadOnlyList<ApiKeyDto>> ReadAsync(IQueryable<ApiKey> keys, CancellationToken cancellationToken)
    {
        var rows = await keys.AsNoTracking()
            .OrderBy(static k => k.EndedAt != null)
            .ThenByDescending(static k => k.CreatedAt)
            .ThenBy(static k => k.Id)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var owners = rows.Select(static k => k.UserId).Distinct().ToList();
        var people = await db.Users.AsNoTracking().Where(u => owners.Contains(u.Id)).ToDictionaryAsync(static u => u.Id, static u => u.FullName, cancellationToken);
        var organizations = (await registry.GetAllAsync(cancellationToken)).ToDictionary(static o => o.Id);
        return rows.ConvertAll(k => new ApiKeyDto(
            k.Id,
            k.Name,
            ApiKeyToken.ShowBeginning(k.Id),
            k.UserId,
            people.GetValueOrDefault(k.UserId, string.Empty),
            organizations.GetValueOrDefault(k.OrganizationId)?.Code ?? string.Empty,
            organizations.GetValueOrDefault(k.OrganizationId)?.Name ?? string.Empty,
            [.. k.ListScopes().Select(ApiKeyScopes.Describe)],
            k.CreatedAt,
            k.ExpiresAt,
            k.LastUsedAt,
            k.LastUsedAddress,
            k.EndedAt,
            k.EndReason));
    }
}
