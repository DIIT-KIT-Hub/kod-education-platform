using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Integrations.Webhooks.Queries.ListWebhooks;

/// <summary>
/// Reads the webhooks by their names.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListWebhooksHandler(OrganizationDbContext db) : IRequestHandler<ListWebhooksQuery, IReadOnlyList<WebhookDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<WebhookDto>> HandleAsync(ListWebhooksQuery request, CancellationToken cancellationToken)
    {
        var rows = await db.WebhookSubscriptions.AsNoTracking().OrderBy(static s => s.Name).ThenBy(static s => s.Id).ToListAsync(cancellationToken);
        var authors = rows.Select(static s => s.CreatedById).Distinct().ToList();
        var people = await db.Members.AsNoTracking().Where(m => authors.Contains(m.Id)).ToDictionaryAsync(static m => m.Id, static m => m.FullName, cancellationToken);
        return rows.ConvertAll(s => new WebhookDto(
            s.Id,
            s.Name,
            s.Url,
            s.ListEvents(),
            s.IsActive,
            s.ConsecutiveFailures,
            s.DisabledAt,
            s.DisabledReason,
            s.CreatedAt,
            people.GetValueOrDefault(s.CreatedById),
            WebhookService.RevisionOf(s)));
    }
}
