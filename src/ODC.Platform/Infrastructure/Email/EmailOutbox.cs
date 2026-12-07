using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// The outbox of e-mails (scoped): every message becomes a row of the master table <c>email_outbox</c> (encrypted: a
/// message may hold an activation code) before the request that causes it is acknowledged — with the save of the change
/// (<see cref="Enqueue"/>) or in a save of its own (<see cref="SendAsync"/>) — and <see cref="SmtpEmailSender"/> sends from
/// there with retries, so a restart, a mail server that is down or ten thousand invitations of an import lose nothing.
/// </summary>
/// <param name="options">The e-mail settings.</param>
/// <param name="queue">The encryption and the sender's wake signal.</param>
/// <param name="master">The master database of the scope (<see cref="Enqueue"/>).</param>
/// <param name="scopes">Creates the scope of a save of its own (<see cref="SendAsync"/>).</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class EmailOutbox(
    IOptions<EmailOptions> options,
    EmailQueue queue,
    MasterDbContext master,
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<EmailOutbox> logger) : IEmailOutbox
{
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

        master.OutboxEmails.Add(new OutboxEmail(queue.Seal(message), time.GetUtcNow()));
        if (!_wakesAfterSave)
        {
            _wakesAfterSave = true;
            master.SavedChanges += (_, _) => queue.Wake();
        }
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
        own.OutboxEmails.AddRange(messages.Select(m => new OutboxEmail(queue.Seal(m), now)));
        await own.SaveChangesAsync(cancellationToken);
        queue.Wake();
    }

    /// <summary>
    /// Logs a message that was not queued.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "E-mail is not configured (Email:Host, Email:FromAddress); an e-mail was not sent")]
    private static partial void LogDisabled(ILogger logger);
}
