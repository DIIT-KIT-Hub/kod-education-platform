using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// Tells every administrator of the platform by e-mail what became of a maintenance, whoever did it: closing the cabinet
/// is a power that is never used unseen. Only addresses their owners proved are written to.
/// </summary>
/// <param name="master">The master database (the accounts).</param>
/// <param name="across">Finds the administrators in every organization.</param>
/// <param name="outbox">Stores the e-mails for the sender.</param>
/// <param name="options">The e-mail settings (the address of the cabinet).</param>
internal sealed class MaintenanceEmails(MasterDbContext master, IAcrossOrganizations across, IEmailOutbox outbox, IOptions<EmailOptions> options)
{
    /// <summary>
    /// Queues the e-mails.
    /// </summary>
    /// <param name="window">The window as it is now.</param>
    /// <param name="step">What happened to it.</param>
    /// <param name="actorId">Who did it; nobody for the operator's command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task SendAsync(MaintenanceWindow window, MaintenanceStep step, Guid? actorId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!outbox.IsEnabled)
        {
            return;
        }

        var administrators = await across.FindHoldersAsync(Permissions.Administration.AllOrganizations, cancellationToken);
        var recipients = await master.Users
            .Where(u => administrators.Contains(u.Id) && u.IsActive && u.PasswordHash != null && u.Email != null && u.EmailConfirmed)
            .OrderBy(static u => u.Id)
            .Select(static u => new { Email = u.Email!, Name = u.LastName + " " + u.FirstName, u.Language })
            .ToListAsync(cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        var actor = actorId is { } id
            ? await master.Users.Where(u => u.Id == id).Select(static u => u.LastName + " " + u.FirstName).FirstOrDefaultAsync(cancellationToken)
            : null;
        var url = $"{options.Value.SiteUrl.TrimEnd('/')}/admin/maintenance";
        var messages = recipients.ConvertAll(recipient => EmailLayout.InLanguage(
            recipient.Language,
            () => EmailLayout.Render(recipient.Email, recipient.Name, EmailPriority.Notice, Compose(window, step, actor, url))));
        await outbox.SendAsync(messages, cancellationToken);
    }

    /// <summary>
    /// Composes the e-mail in the current language.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="step">What happened to it.</param>
    /// <param name="actor">The name of who did it, or nothing for the operator's command.</param>
    /// <param name="url">The address of the administration's page.</param>
    /// <returns>The content.</returns>
    private static EmailContent Compose(MaintenanceWindow window, MaintenanceStep step, string? actor, string url)
    {
        var (title, intro) = Say(step);
        var (endLabel, end) = window.EndedAt is { } ended ? (Texts.T("Завершено"), ended) : (Texts.T("Плановий кінець"), window.EndsAt);
        return new EmailContent(
            title,
            Texts.T("Обслуговування"),
            title,
            intro,
            [
                new(Texts.T("Режим"), window.Mode == MaintenanceMode.Full ? Texts.T("Повне закриття") : Texts.T("Лише перегляд")),
                new(Texts.T("Початок"), Moment(window.StartsAt)),
                new(endLabel, Moment(end)),
                new(Texts.T("Хто це зробив"), actor ?? Texts.T("Оператор сервера")),
            ],
            null,
            Texts.T("Відкрити обслуговування"),
            url,
            Texts.T("Ви отримали цей лист, бо керуєте платформою КОД. Час указано за Києвом. Лист надіслано автоматично, відповідати на нього не потрібно."));
    }

    /// <summary>
    /// Says what happened, in the current language.
    /// </summary>
    /// <param name="step">What happened.</param>
    /// <returns>The title and the sentence under it.</returns>
    private static (string Title, string Intro) Say(MaintenanceStep step) => step switch
    {
        MaintenanceStep.Scheduled => (Texts.T("Заплановано обслуговування КОД"), Texts.T("Кабінет буде обмежено або закрито на час обслуговування. Воно почнеться автоматично в запланований час.")),
        MaintenanceStep.Started => (Texts.T("Розпочато обслуговування КОД"), Texts.T("Кабінет уже обмежено або закрито на час обслуговування.")),
        MaintenanceStep.Changed => (Texts.T("Змінено обслуговування КОД"), Texts.T("План обслуговування змінено. Нижче він такий, як є тепер.")),
        MaintenanceStep.Cancelled => (Texts.T("Скасовано обслуговування КОД"), Texts.T("Заплановане обслуговування не відбудеться: кабінет працює як звичайно.")),
        _ => (Texts.T("Завершено обслуговування КОД"), Texts.T("Обслуговування завершено: кабінет знову працює як звичайно.")),
    };

    /// <summary>
    /// Writes a moment in Kyiv time and the current language.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text.</returns>
    private static string Moment(DateTimeOffset moment)
        => TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).ToString("d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture);
}
