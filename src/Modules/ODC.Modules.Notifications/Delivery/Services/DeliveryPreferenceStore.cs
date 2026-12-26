using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Modules.Notifications.Push.Persistence;
using ODC.Modules.Notifications.Telegram.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Reads and changes how the accounts want to be told (master database).
/// </summary>
/// <param name="master">The master database.</param>
internal sealed class DeliveryPreferenceStore(MasterDbContext master)
{
    /// <summary>
    /// How often a change that lost a race (another change of the same account at once) is made.
    /// </summary>
    private const int Attempts = 3;

    /// <summary>
    /// Reads the preferences of accounts (four reads, whatever their number).
    /// </summary>
    /// <param name="userIds">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The preferences of an account; the defaults for one without rows.</returns>
    public async Task<Func<Guid, DeliveryPreferences>> ReadAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        var settings = await master.NotificationSettings.AsNoTracking().Where(s => ids.Contains(s.UserId)).ToDictionaryAsync(static s => s.UserId, cancellationToken);
        var modes = (await master.NotificationPreferences.AsNoTracking().Where(p => ids.Contains(p.UserId)).ToListAsync(cancellationToken)).ToLookup(static p => p.UserId);
        var pushed = await master.PushSubscriptions.AsNoTracking().Where(s => ids.Contains(s.UserId)).Select(static s => s.UserId).Distinct().ToListAsync(cancellationToken);
        var linked = await master.TelegramLinks.AsNoTracking().Where(l => ids.Contains(l.UserId)).Select(static l => l.UserId).ToListAsync(cancellationToken);
        return user => Of(settings.GetValueOrDefault(user), modes[user]) with { PushConnected = pushed.Contains(user), TelegramConnected = linked.Contains(user) };
    }

    /// <summary>
    /// Changes the preferences of an account and saves them with whatever else the master's unit of work holds. Every change
    /// takes the next revision, whichever of the account's rows it touches, so changes made at once meet in one row.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="change">Gives the new preferences from the current ones; asked again after a lost race.</param>
    /// <param name="beforeSave">Adds what goes with the save (the audit entry); called only when something changes, once per
    /// attempt.</param>
    /// <param name="shownRevision">The revision the new preferences were chosen on; <see langword="null"/> for a change that
    /// holds whatever the others are (a link of an e-mail that only stops e-mails).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What became of the change. One that asks for what is saved already is never outdated: a request whose answer was
    /// lost may be sent again.</returns>
    public async Task<PreferenceChange> ChangeAsync(
        Guid userId,
        Func<DeliveryPreferences, DeliveryPreferences> change,
        Action beforeSave,
        int? shownRevision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(beforeSave);
        for (var attempt = 1; ; attempt++)
        {
            var settings = await master.NotificationSettings.FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);
            var rows = await master.NotificationPreferences.Where(p => p.UserId == userId).ToListAsync(cancellationToken);
            var current = Of(settings, rows);
            var wanted = change(current);
            if (IsSame(current, wanted))
            {
                return PreferenceChange.Nothing;
            }

            if (shownRevision is { } shown && shown != current.Revision)
            {
                return PreferenceChange.Outdated;
            }

            Apply(userId, settings, rows, current, wanted);
            beforeSave();
            try
            {
                await master.SaveChangesAsync(cancellationToken);
                return PreferenceChange.Saved;
            }
            catch (DbUpdateException exception) when (attempt < Attempts && DatabaseErrors.IsRace(exception))
            {
                // A parallel request changed the account's choices: decided again on what it left.
                master.DiscardChanges();
            }
        }
    }

    /// <summary>
    /// Joins the rows of an account, without what the person connected (<see cref="ReadAsync"/> adds it).
    /// </summary>
    /// <param name="settings">The settings, or <see langword="null"/> without a row.</param>
    /// <param name="modes">The modes chosen.</param>
    /// <returns>The preferences.</returns>
    private static DeliveryPreferences Of(NotificationSettings? settings, IEnumerable<NotificationPreference> modes)
    {
        var rows = modes.ToList();
        return new DeliveryPreferences
        {
            Revision = settings?.Revision ?? 0,
            EmailEnabled = settings?.EmailEnabled ?? DeliveryPreferences.Default.EmailEnabled,
            DigestHour = settings?.DigestHour ?? DeliveryPreferences.DefaultDigestHour,
            Email = rows.ToDictionary(static p => p.Category, static p => p.Email),
            Push = rows.Where(static p => p.Push is not null).ToDictionary(static p => p.Category, static p => p.Push.GetValueOrDefault()),
            Telegram = rows.Where(static p => p.Telegram is not null).ToDictionary(static p => p.Category, static p => p.Telegram.GetValueOrDefault()),
        };
    }

    /// <summary>
    /// Whether two preferences tell the person the same way, whether a mode was chosen or is the default.
    /// </summary>
    /// <param name="current">The current preferences.</param>
    /// <param name="wanted">The new ones.</param>
    /// <returns>True when nothing differs.</returns>
    private static bool IsSame(DeliveryPreferences current, DeliveryPreferences wanted)
        => wanted.EmailEnabled == current.EmailEnabled
            && wanted.DigestHour == current.DigestHour
            && Enum.GetValues<NotificationCategory>().All(category => ModesOf(wanted, category) == ModesOf(current, category));

    /// <summary>
    /// The modes of a category in every channel.
    /// </summary>
    /// <param name="preferences">The preferences.</param>
    /// <param name="category">The category.</param>
    /// <returns>The modes.</returns>
    private static (DeliveryMode Email, DeliveryMode Push, DeliveryMode Telegram) ModesOf(DeliveryPreferences preferences, NotificationCategory category)
        => (preferences.EmailModeOf(category), preferences.PushModeOf(category), preferences.TelegramModeOf(category));

    /// <summary>
    /// Writes what differs into the tracked rows with the next revision; a category that keeps its mode gets no row.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="settings">The settings, or <see langword="null"/> without a row.</param>
    /// <param name="rows">The modes chosen.</param>
    /// <param name="current">The current preferences.</param>
    /// <param name="wanted">The new ones.</param>
    private void Apply(Guid userId, NotificationSettings? settings, List<NotificationPreference> rows, DeliveryPreferences current, DeliveryPreferences wanted)
    {
        if (settings is null)
        {
            settings = new NotificationSettings(userId);
            master.NotificationSettings.Add(settings);
        }

        settings.Set(wanted.EmailEnabled, wanted.DigestHour);
        settings.Advance();

        foreach (var category in Enum.GetValues<NotificationCategory>().Where(category => ModesOf(wanted, category) != ModesOf(current, category)))
        {
            var (email, push, telegram) = ModesOf(wanted, category);
            var row = rows.Find(p => p.Category == category);
            if (row is null)
            {
                // The first choice of a category for any channel keeps the mode its e-mails have now.
                row = new NotificationPreference(userId, category, email);
                master.NotificationPreferences.Add(row);
            }

            row.SetEmail(email);
            if (push != current.PushModeOf(category))
            {
                row.SetPush(push);
            }

            if (telegram != current.TelegramModeOf(category))
            {
                row.SetTelegram(telegram);
            }
        }
    }
}
