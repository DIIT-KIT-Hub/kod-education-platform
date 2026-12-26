using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Communication.Tickets.EventHandlers;

/// <summary>
/// E-mails about requests: everyone who handles requests learns about a new one by e-mail at an address they proved
/// (review R1-X01), in their own language (a
/// reaction to <see cref="TicketSubmitted"/>, so submitting a request never waits for it). Requests live in the master
/// database, so the reaction needs no organization: the author's position is read in their home organization.
/// </summary>
/// <param name="db">The master database (requests, accounts).</param>
/// <param name="across">Finds who handles requests (in every organization) and the author's home organization.</param>
/// <param name="outbox">Stores the e-mails for the sender.</param>
/// <param name="options">The e-mail settings (the address of the cabinet).</param>
internal sealed class TicketMail(MasterDbContext db, IAcrossOrganizations across, IEmailOutbox outbox, IOptions<EmailOptions> options) : IDomainEventHandler<TicketSubmitted>
{
    /// <summary>
    /// The length of the beginning of the description quoted in the e-mail.
    /// </summary>
    private const int QuoteLength = 600;

    /// <summary>
    /// Sends every handler of requests except the author an e-mail about a new request.
    /// </summary>
    /// <param name="domainEvent">The new request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the e-mails are queued.</returns>
    public async Task HandleAsync(TicketSubmitted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (!outbox.IsEnabled)
        {
            return;
        }

        if (await db.Tickets.FirstOrDefaultAsync(t => t.Id == domainEvent.TicketId, cancellationToken) is not { } ticket)
        {
            return; // Nothing to tell about: a request that is gone.
        }

        // Only addresses their owners proved (review R1-X01): the e-mail quotes the request and names its author, and an
        // address changed since (by an administrator, in the profile) may be a mistyped one of a stranger.
        var handlers = await across.FindHoldersAsync(Permissions.Tickets.Manage, cancellationToken);
        var recipients = await db.Users
            .Where(u => handlers.Contains(u.Id) && u.Id != ticket.AuthorId && u.Email != null && u.EmailConfirmed)
            .OrderBy(static u => u.Id)
            .Select(static u => new { Email = u.Email!, Name = u.LastName + " " + u.FirstName, u.Language })
            .ToListAsync(cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        var author = await db.Users
            .Where(u => u.Id == ticket.AuthorId)
            .Select(static u => new
            {
                Name = u.LastName + " " + u.FirstName + (u.MiddleName != null ? " " + u.MiddleName : string.Empty),
            })
            .FirstAsync(cancellationToken);
        var position = await PositionOfAsync(ticket.AuthorId, cancellationToken);
        var url = $"{options.Value.SiteUrl.TrimEnd('/')}/requests/{ticket.Id}";
        var description = domainEvent.Description;
        var quote = description.Length > QuoteLength ? description[..QuoteLength].TrimEnd() + "…" : description;

        var messages = new List<EmailMessage>();
        foreach (var recipient in recipients)
        {
            messages.Add(EmailLayout.InLanguage(recipient.Language, () => EmailLayout.Render(recipient.Email, recipient.Name, EmailPriority.Notice, new EmailContent(
                Texts.T("Нове звернення до підтримки № {0}: {1}", ticket.Number, ticket.Subject),
                Texts.T("Нове звернення до підтримки"),
                ticket.Subject,
                Texts.T("{0} створює звернення до підтримки. Відкрийте його в кабінеті, щоб відповісти або взяти в роботу.", author.Name),
                [
                    new(Texts.T("Номер"), $"№{ticket.Number}"),
                    new(Texts.T("Категорія"), CategoryName(ticket.Category)),
                    new(Texts.T("Пріоритет"), PriorityName(ticket.Priority)),
                    new(Texts.T("Автор"), position is not null ? $"{author.Name}, {position}" : author.Name),
                    new(Texts.T("Подано"), TimeZoneInfo.ConvertTime(ticket.CreatedAt, KyivTime.Zone).ToString("d MMMM yyyy, HH:mm", System.Globalization.CultureInfo.CurrentCulture)),
                ],
                quote,
                Texts.T("Відкрити звернення"),
                url,
                Texts.T("Ви отримали цей лист, бо опрацьовуєте звернення до підтримки в КОД. Лист надіслано автоматично, відповідати на нього не потрібно.")))));
        }

        // Stored before the reaction counts as done: a failure is a failed attempt the outbox tries again.
        await outbox.SendAsync(messages, cancellationToken);
    }

    /// <summary>
    /// Names a category of requests in the current language.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The name.</returns>
    private static string CategoryName(TicketCategory category) => category switch
    {
        TicketCategory.Bug => Texts.In("ticket-category", "Помилка"),
        TicketCategory.Suggestion => Texts.T("Пропозиція"),
        TicketCategory.Question => Texts.T("Запитання"),
        TicketCategory.Access => Texts.T("Доступ і права"),
        _ => Texts.In("ticket-category", "Інше"),
    };

    /// <summary>
    /// Names a priority of requests in the current language.
    /// </summary>
    /// <param name="priority">The priority.</param>
    /// <returns>The name.</returns>
    private static string PriorityName(TicketPriority priority) => priority switch
    {
        TicketPriority.Low => Texts.T("Низький"),
        TicketPriority.High => Texts.T("Високий"),
        TicketPriority.Critical => Texts.T("Критичний"),
        _ => Texts.T("Звичайний"),
    };

    /// <summary>
    /// The primary position of the author in their home organization (none for a person without one).
    /// </summary>
    /// <param name="authorId">The author.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The position with its unit, or null.</returns>
    private async Task<string?> PositionOfAsync(Guid authorId, CancellationToken cancellationToken)
    {
        if (await across.GetHomeAsync(authorId, cancellationToken) is not { } home)
        {
            return null;
        }

        string? position = null;
        await across.RunInAsync(home, async services =>
            position = (await services.GetRequiredService<PositionDirectory>().GetPrimaryAsync(authorId, cancellationToken))?.InUnit);
        return position;
    }
}
