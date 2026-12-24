using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Reads and changes how the accounts want to be told (master database).
/// </summary>
/// <param name="master">The master database.</param>
internal sealed class DeliveryPreferenceStore(MasterDbContext master)
{
    /// <summary>
    /// How often a change that lost a race (the first rows of an account written twice at once) is made.
    /// </summary>
    private const int Attempts = 3;

    /// <summary>
    /// Reads the preferences of accounts (two reads, whatever their number).
    /// </summary>
    /// <param name="userIds">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preferences of an account; the defaults for one without rows.</returns>
    public async Task<Func<Guid, DeliveryPreferences>> ReadAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        var settings = await master.NotificationSettings.AsNoTracking().Where(s => ids.Contains(s.UserId)).ToDictionaryAsync(static s => s.UserId, cancellationToken);
        var modes = (await master.NotificationPreferences.AsNoTracking().Where(p => ids.Contains(p.UserId)).ToListAsync(cancellationToken)).ToLookup(static p => p.UserId);
        return user => Of(settings.GetValueOrDefault(user), modes[user]);
    }

    /// <summary>
    /// Changes the preferences of an account and saves them with whatever else the master's unit of work holds.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="change">Gives the new preferences from the current ones; asked again after a lost race.</param>
    /// <param name="beforeSave">Adds what goes with the save (the audit entry); called only when something changes, once per
    /// attempt.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether anything changed.</returns>
    public async Task<bool> ChangeAsync(Guid userId, Func<DeliveryPreferences, DeliveryPreferences> change, Action beforeSave, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(beforeSave);
        for (var attempt = 1; ; attempt++)
        {
            var settings = await master.NotificationSettings.FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);
            var rows = await master.NotificationPreferences.Where(p => p.UserId == userId).ToListAsync(cancellationToken);
            var current = Of(settings, rows);
            if (!Apply(userId, settings, rows, current, change(current)))
            {
                return false;
            }

            beforeSave();
            try
            {
                await master.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateException exception) when (attempt < Attempts && DatabaseErrors.IsRace(exception))
            {
                // A parallel request wrote the account's first rows: decided again on what it left.
                master.DiscardChanges();
            }
        }
    }

    /// <summary>
    /// Joins the rows of an account.
    /// </summary>
    /// <param name="settings">The settings, or <see langword="null"/> without a row.</param>
    /// <param name="modes">The modes chosen.</param>
    /// <returns>The preferences.</returns>
    private static DeliveryPreferences Of(NotificationSettings? settings, IEnumerable<NotificationPreference> modes) => new()
    {
        EmailEnabled = settings?.EmailEnabled ?? DeliveryPreferences.Default.EmailEnabled,
        DigestHour = settings?.DigestHour ?? DeliveryPreferences.DefaultDigestHour,
        Email = modes.ToDictionary(static p => p.Category, static p => p.Email),
    };

    /// <summary>
    /// Writes what differs into the tracked rows; a category that keeps its mode gets no row.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="settings">The settings, or <see langword="null"/> without a row.</param>
    /// <param name="rows">The modes chosen.</param>
    /// <param name="current">The current preferences.</param>
    /// <param name="wanted">The new ones.</param>
    /// <returns>Whether anything differs.</returns>
    private bool Apply(Guid userId, NotificationSettings? settings, List<NotificationPreference> rows, DeliveryPreferences current, DeliveryPreferences wanted)
    {
        var changed = false;
        if (wanted.EmailEnabled != current.EmailEnabled || wanted.DigestHour != current.DigestHour)
        {
            if (settings is null)
            {
                settings = new NotificationSettings(userId);
                master.NotificationSettings.Add(settings);
            }

            settings.Set(wanted.EmailEnabled, wanted.DigestHour);
            changed = true;
        }

        foreach (var category in Enum.GetValues<NotificationCategory>())
        {
            var mode = wanted.EmailModeOf(category);
            if (mode == current.EmailModeOf(category))
            {
                continue;
            }

            if (rows.Find(p => p.Category == category) is { } row)
            {
                row.SetEmail(mode);
            }
            else
            {
                master.NotificationPreferences.Add(new NotificationPreference(userId, category, mode));
            }

            changed = true;
        }

        return changed;
    }
}
