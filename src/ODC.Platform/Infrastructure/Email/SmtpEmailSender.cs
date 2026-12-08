using System.Security.Cryptography;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeKit;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Sends the due e-mails of the master table <c>email_outbox</c> (written by <see cref="EmailOutbox"/>; woken by it, else every
/// few seconds)
/// over SMTP (MailKit), up to <see cref="BatchSize"/> through one connection. A sent message and one the
/// server refuses for good (a 5xx answer, a malformed address) are deleted; a failed connection or a temporary refusal
/// tries the message again later (<see cref="OutboxEmail.Failed"/>: a growing pause, at most
/// <see cref="OutboxEmail.MaxAttempts"/> times). The rows are claimed for a lease in one statement (<c>FOR UPDATE SKIP
/// LOCKED</c>), so two instances never send one message at once. Addresses are never logged. With <see cref="EmailOptions.PickupDirectory"/>
/// the messages are written as <c>.eml</c> files instead (development, tests).
/// </summary>
/// <param name="queue">The encryption of the messages and the wake signal of the outbox.</param>
/// <param name="scopes">Creates scopes of the master database.</param>
/// <param name="options">The e-mail settings.</param>
/// <param name="environment">The host environment (the pickup folder).</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SmtpEmailSender(
    EmailQueue queue,
    IServiceScopeFactory scopes,
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    TimeProvider time,
    ILogger<SmtpEmailSender> logger) : BackgroundService
{
    /// <summary>
    /// The most messages sent through one connection.
    /// </summary>
    public const int BatchSize = 50;

    /// <summary>
    /// How long a message that failed every attempt is kept.
    /// </summary>
    private static readonly TimeSpan FailedKept = TimeSpan.FromDays(7);

    /// <summary>
    /// How long claimed messages belong to the instance sending them.
    /// </summary>
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How often the table is looked at without a new message.
    /// </summary>
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(15);

    /// <summary>
    /// When the failed messages were last cleared.
    /// </summary>
    private DateTimeOffset _cleared;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsConfigured)
        {
            LogNotConfigured(logger);
        }

        await SendAsync(stoppingToken);
    }

    /// <summary>
    /// Logs that nothing is sent.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail is not configured (Email:Host, Email:FromAddress): no e-mails are sent")]
    private static partial void LogNotConfigured(ILogger logger);

    /// <summary>
    /// Logs sent messages.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Sent {Count} e-mail(s)")]
    private static partial void LogSent(ILogger logger, int count);

    /// <summary>
    /// Logs messages that are tried again later.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} e-mail(s) were not sent; they are tried again later")]
    private static partial void LogDeferred(ILogger logger, int count, Exception exception);

    /// <summary>
    /// Logs a message refused for good.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The refusal.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server refused an e-mail for good")]
    private static partial void LogRefused(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a failed round of sending.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A round of sending e-mails failed")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Builds the MIME message.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="settings">The e-mail settings.</param>
    /// <returns>The MIME message.</returns>
    private static MimeMessage ToMime(EmailMessage message, EmailOptions settings)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(settings.FromName, string.IsNullOrWhiteSpace(settings.FromAddress) ? "no-reply@localhost" : settings.FromAddress));
        mime.To.Add(new MailboxAddress(message.ToName, message.To));
        mime.Subject = message.Subject;

        // RFC 3834: an automatic message, so mail programs do not send out-of-office answers to it.
        mime.Headers.Add("Auto-Submitted", "auto-generated");
        mime.Body = new BodyBuilder { HtmlBody = message.Html, TextBody = message.Text }.ToMessageBody();
        return mime;
    }

    /// <summary>
    /// Sends the due messages whenever new ones arrive or the poll interval passes.
    /// </summary>
    /// <param name="stoppingToken">Stops the loop.</param>
    /// <returns>A task.</returns>
    private async Task SendAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await queue.WaitAsync(Poll, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (!options.Value.IsConfigured)
            {
                continue;
            }

            try
            {
                while (await SendDueAsync(stoppingToken) == BatchSize)
                {
                }

                await ClearFailedAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                LogRoundFailed(logger, exception);
            }
        }
    }

    /// <summary>
    /// Sends one batch of due messages (claimed for a lease).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many messages were due.</returns>
    private async Task<int> SendDueAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = time.GetUtcNow();

        // One statement claims the due rows for a lease (no transaction held while the mail server answers): another
        // instance skips them, and a crash in the middle makes them due again only after the lease.
        var leased = now + Lease;
        var due = await master.OutboxEmails.FromSql($"UPDATE email_outbox SET next_attempt_at = {leased} WHERE id IN (SELECT id FROM email_outbox WHERE failed_at IS NULL AND next_attempt_at <= {now} ORDER BY created_at LIMIT {BatchSize} FOR UPDATE SKIP LOCKED) RETURNING *")
            .ToListAsync(cancellationToken);
        if (due.Count == 0)
        {
            return 0;
        }

        var failures = await DeliverAsync(due, cancellationToken);
        foreach (var row in due)
        {
            if (failures.TryGetValue(row.Id, out var error))
            {
                row.Failed(now, error);
            }
            else
            {
                master.OutboxEmails.Remove(row);
            }
        }

        // The outcome is kept even when the stop comes now: a sent message is never sent again.
        await master.SaveChangesAsync(CancellationToken.None);
        return due.Count;
    }

    /// <summary>
    /// Delivers messages: through the pickup folder or one SMTP connection.
    /// </summary>
    /// <param name="rows">The messages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The kind of failure of each message that is tried again later (the others are done).</returns>
    private async Task<Dictionary<Guid, string>> DeliverAsync(List<OutboxEmail> rows, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var failures = new Dictionary<Guid, string>();
        var messages = new List<(OutboxEmail Row, EmailMessage Message)>();
        foreach (var row in rows)
        {
            try
            {
                messages.Add((row, queue.Open(row.Payload)));
            }
            catch (Exception exception) when (exception is CryptographicException or InvalidDataException or System.Text.Json.JsonException)
            {
                // Unreadable (the keys were replaced): it can never be sent.
                LogRefused(logger, exception);
            }
        }

        if (settings.UsesPickupDirectory)
        {
            var folder = Path.GetFullPath(settings.PickupDirectory!, environment.ContentRootPath);
            Directory.CreateDirectory(folder);
            foreach (var (_, message) in messages)
            {
                var path = Path.Combine(folder, FormattableString.Invariant($"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.eml"));
                await ToMime(message, settings).WriteToAsync(path, cancellationToken);
            }

            LogSent(logger, messages.Count);
            return failures;
        }

        using var client = new SmtpClient();
        try
        {
            var security = settings.Security switch
            {
                EmailSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
                EmailSecurity.None => SecureSocketOptions.None,
                _ => SecureSocketOptions.StartTls,
            };
            await client.ConnectAsync(settings.Host ?? string.Empty, settings.Port, security, cancellationToken);
            if (!string.IsNullOrEmpty(settings.UserName))
            {
                await client.AuthenticateAsync(settings.UserName, settings.Password ?? string.Empty, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            LogDeferred(logger, messages.Count, exception);
            return messages.ToDictionary(static m => m.Row.Id, _ => exception.GetType().Name);
        }

        var sent = 0;
        for (var index = 0; index < messages.Count; index++)
        {
            var (row, message) = messages[index];
            try
            {
                await client.SendAsync(new SendRequest(ToMime(message, settings)), cancellationToken);
                sent++;
            }
            catch (SmtpCommandException exception) when ((int)exception.StatusCode < 500)
            {
                // A temporary refusal (4xx): later.
                failures[row.Id] = $"{exception.GetType().Name} {(int)exception.StatusCode}";
            }
            catch (Exception exception) when (exception is SmtpCommandException or ParseException or FormatException)
            {
                // A wrong address or a permanent refusal (5xx): this message is dropped, the connection is still good.
                LogRefused(logger, exception);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                // The connection broke: this and the rest later.
                LogDeferred(logger, messages.Count - index, exception);
                foreach (var (rest, _) in messages.Skip(index))
                {
                    failures[rest.Id] = exception.GetType().Name;
                }

                break;
            }
        }

        if (client.IsConnected)
        {
            await client.DisconnectAsync(quit: true, cancellationToken);
        }

        LogSent(logger, sent);
        return failures;
    }

    /// <summary>
    /// Deletes the messages that failed every attempt a week ago (once an hour).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task ClearFailedAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (now - _cleared < TimeSpan.FromHours(1))
        {
            return;
        }

        _cleared = now;
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var before = now - FailedKept;
        await master.OutboxEmails.Where(e => e.FailedAt != null && e.FailedAt < before).ExecuteDeleteAsync(cancellationToken);
    }
}
