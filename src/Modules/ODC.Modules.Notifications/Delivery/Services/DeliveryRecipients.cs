using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Reads the accounts of recipients with their preferences.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="preferences">The preferences.</param>
internal sealed class DeliveryRecipients(MasterDbContext master, DeliveryPreferenceStore preferences)
{
    /// <summary>
    /// Reads accounts (three reads, whatever their number).
    /// </summary>
    /// <param name="userIds">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The recipients by account; one that is gone is missing.</returns>
    public async Task<Dictionary<Guid, DeliveryRecipient>> ReadAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        var chosen = await preferences.ReadAsync(ids, cancellationToken);
        var users = await master.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken);
        return users.ToDictionary(
            static u => u.Id,
            u => new DeliveryRecipient(u.Id, u.FullName, u.Email, u.EmailConfirmed, u.IsActive, u.Language, chosen(u.Id)));
    }
}
