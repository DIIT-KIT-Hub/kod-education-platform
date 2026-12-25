using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// The outbox of e-mails (scoped): every message becomes a row of the master table <c>email_outbox</c> (encrypted: a
/// message may hold an activation code) before the request that causes it is acknowledged — with the save of the change
/// (<see cref="Enqueue"/>) or in a save of its own (<see cref="SendAsync"/>) — and <see cref="SmtpEmailSender"/> sends from
/// there with retries, so a restart, a mail server that is down or ten thousand invitations of an import lose nothing.
/// The messages a reaction to an integration event sends get identifiers derived from that event's outbox message
/// (<see cref="KeyOf"/>): a second delivery of the reaction queues nothing that is still waiting and sends again, with
/// the same <c>Message-ID</c>, only what already went (review R4-Q04).
/// </summary>
/// <param name="options">The e-mail settings.</param>
/// <param name="queue">The encryption and the sender's wake signal.</param>
/// <param name="wake">Wakes the sender after the commit of a transaction its caller opened.</param>
/// <param name="master">The master database of the scope (<see cref="Enqueue"/>).</param>
/// <param name="scopes">Creates the scope of a save of its own (<see cref="SendAsync"/>).</param>
/// <param name="delivered">The outbox message whose reaction runs in this scope, if any.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class EmailOutbox(
    IOptions<EmailOptions> options,
    EmailQueue queue,
    EmailWakeInterceptor wake,
    MasterDbContext master,
    IServiceScopeFactory scopes,
    DeliveredMessage delivered,
    TimeProvider time,
    ILogger<EmailOutbox> logger) : IEmailOutbox
{
    /// <summary>
    /// The rows <see cref="Enqueue"/> added in this scope (<see cref="Discard"/> takes back those not written yet).
    /// </summary>
    private readonly List<OutboxEmail> _enqueued = [];

    /// <summary>
    /// Whether the sender is woken after the scope's next save of the master database.
    /// </summary>
    private bool _wakesAfterSave;

    /// <inheritdoc />
    public bool IsEnabled => options.Value.IsConfigured;

    /// <inheritdoc />
    public void Enqueue(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!IsEnabled)
        {
            LogDisabled(logger);
            return;
        }

        var row = new OutboxEmail(queue.Seal(EmailLayout.WithSite(message, options.Value.SiteUrl)), time.GetUtcNow(), priority: message.Priority);
        master.OutboxEmails.Add(row);
        _enqueued.Add(row);
        if (!_wakesAfterSave)
        {
            _wakesAfterSave = true;
            master.SavedChanges += (_, _) =>
            {
                // Inside a transaction of the caller the rows are visible only once it commits.
                if (master.Database.CurrentTransaction is null)
                {
                    queue.Wake();
                }
                else
                {
                    wake.Pending = true;
                }
            };
        }
    }

    /// <inheritdoc />
    public void Discard()
    {
        foreach (var row in _enqueued)
        {
            var entry = master.Entry(row);
            if (entry.State == EntityState.Added)
            {
                entry.State = EntityState.Detached;
            }
        }

        _enqueued.Clear();
    }

    /// <inheritdoc />
    public async Task SendAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (messages.Count == 0)
        {
            return;
        }

        if (!IsEnabled)
        {
            LogDisabled(logger);
            return;
        }

        // A unit of work of its own: the caller's pending changes are not saved with the messages.
        await using var scope = scopes.CreateAsyncScope();
        var own = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = time.GetUtcNow();
        var alike = new Dictionary<(string To, string Subject), int>();
        var rows = messages.Select(m =>
        {
            if (delivered.Id is not { } origin)
            {
                return (Message: m, Id: (Guid?)null);
            }

            // Told apart by what they are, never by their place (review R4-V02): a second delivery may list them in
            // another order, or without one of them.
            var ordinal = alike.GetValueOrDefault((m.To, m.Subject));
            alike[(m.To, m.Subject)] = ordinal + 1;
            return (Message: m, Id: (Guid?)KeyOf(origin, ordinal, m));
        }).ToList();
        if (delivered.Id is not null)
        {
            // A second delivery of the reaction: what is still waiting is not queued twice.
            var ids = rows.Select(static r => r.Id!.Value).ToList();
            var waiting = await own.OutboxEmails.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(static e => e.Id).ToListAsync(cancellationToken);
            rows.RemoveAll(r => waiting.Contains(r.Id!.Value));
            if (rows.Count == 0)
            {
                return;
            }
        }

        own.OutboxEmails.AddRange(rows.Select(r => new OutboxEmail(queue.Seal(EmailLayout.WithSite(r.Message, options.Value.SiteUrl)), now, r.Id, r.Message.Priority)));
        try
        {
            await own.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (delivered.Id is not null && DatabaseErrors.IsUniqueViolation(exception))
        {
            // Two deliveries of the same reaction at once: the other one queued them.
            return;
        }

        queue.Wake();
    }

    /// <summary>
    /// The identifier of a message a reaction sends: derived from the outbox message and the message's recipient and
    /// subject, so the same reaction delivered again names the same e-mail whatever the order of its recipients then
    /// (review R4-V02: the place in the call was part of it, and a database that listed the recipients in another order
    /// made every e-mail a new one).
    /// </summary>
    /// <param name="origin">The outbox message whose reaction sends it.</param>
    /// <param name="ordinal">Its number among those of the call with the same recipient and subject (0: the first).</param>
    /// <param name="message">The message.</param>
    /// <returns>The identifier (a version 8 UUID).</returns>
    internal static Guid KeyOf(Guid origin, int ordinal, EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"odc.email|{origin:N}|{ordinal}|{message.To}|{message.Subject}")));
        var bytes = hash.AsSpan(0, 16).ToArray();
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    /// <summary>
    /// Logs a message that was not queued.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "E-mail is not configured (Email:Host, Email:FromAddress); an e-mail was not sent")]
    private static partial void LogDisabled(ILogger logger);
}
