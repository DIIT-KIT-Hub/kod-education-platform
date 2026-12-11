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
/// server refuses for good for that message or its recipient (<see cref="SmtpRefusals"/>: an unknown mailbox, a policy,
/// a malformed address) are deleted; a failed connection, a temporary refusal or a refusal caused by the cabinet's own
/// side (its sign-in, sender address, the protocol: review R4-V03 — then the rest of the batch too, nothing dropped)
/// tries the message again later (<see cref="OutboxEmail.Failed"/>: a growing pause, at most
/// <see cref="OutboxEmail.MaxAttempts"/> times). The rows are claimed for a lease in one statement (<c>FOR UPDATE SKIP
/// LOCKED</c>), so two instances never send one message at once: a batch stops trying further messages
/// <see cref="LeaseMargin"/> before its lease runs out, the outcome of every message is saved as soon as the server
/// answered it, and what a stop or the lease left untried is due again at once (review R4-Q03). The one window left —
/// the server took a message and the answer or the save did not come (a stop, a crash) — sends it again with the same
/// <c>Message-ID</c> (the row's identifier), which mail programs show once (review R4-Q04). Addresses are never logged.
/// With <see cref="EmailOptions.PickupDirectory"/> the messages are written as <c>.eml</c> files instead (development,
/// tests).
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
    /// How long before its lease runs out a batch stops trying further messages (another instance may claim them then).
    /// </summary>
    private static readonly TimeSpan LeaseMargin = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How often the table is looked at without a new message.
    /// </summary>
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(15);

    /// <summary>
    /// When the failed messages were last cleared.
    /// </summary>
    private DateTimeOffset _cleared;

    /// <summary>
    /// Builds the MIME message.
    /// </summary>
    /// <param name="id">The message's row: its Message-ID, the same at every attempt (a message sent twice is one
    /// message to the mail programs; review R4-Q04).</param>
    /// <param name="message">The message.</param>
    /// <param name="settings">The e-mail settings.</param>
    /// <returns>The MIME message.</returns>
    internal static MimeMessage ToMime(Guid id, EmailMessage message, EmailOptions settings)
    {
        var from = string.IsNullOrWhiteSpace(settings.FromAddress) ? "no-reply@localhost" : settings.FromAddress;
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(settings.FromName, from));
        mime.MessageId = FormattableString.Invariant($"{id:N}@{from[(from.LastIndexOf('@') + 1)..]}");
        mime.To.Add(new MailboxAddress(message.ToName, message.To));
        mime.Subject = message.Subject;

        // RFC 3834: an automatic message, so mail programs do not send out-of-office answers to it.
        mime.Headers.Add("Auto-Submitted", "auto-generated");
        mime.Body = new BodyBuilder { HtmlBody = message.Html, TextBody = message.Text }.ToMessageBody();
        return mime;
    }

    /// <summary>
    /// Sends one batch of due messages (claimed for a lease). The outcome of each message is saved as soon as the mail
    /// server answered it, so a stop in the middle of a batch sends nothing again that was sent; what the batch did not
    /// try (a stop, a lease about to run out) is given back at once without counting an attempt (review R4-Q03).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many messages were due.</returns>
    internal async Task<int> SendDueAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = time.GetUtcNow();

        // One statement claims the due rows for a lease (no transaction held while the mail server answers): another
        // instance skips them, and a crash in the middle makes them due again only after the lease. RETURNING keeps no
        // order (the subquery's only chooses the rows), so the batch is sorted here: oldest first.
        var leased = now + Lease;
        var claimed = await master.OutboxEmails.FromSql($"UPDATE email_outbox SET next_attempt_at = {leased} WHERE id IN (SELECT id FROM email_outbox WHERE failed_at IS NULL AND next_attempt_at <= {now} ORDER BY created_at, id LIMIT {BatchSize} FOR UPDATE SKIP LOCKED) RETURNING *")
            .ToListAsync(cancellationToken);
        var due = claimed.OrderBy(static r => r.CreatedAt).ThenBy(static r => r.Id).ToList();
        if (due.Count == 0)
        {
            return 0;
        }

        var open = due.ToHashSet();
        async Task SettleAsync(OutboxEmail row, string? error)
        {
            if (error is null)
            {
                master.OutboxEmails.Remove(row);
            }
            else
            {
                row.Failed(time.GetUtcNow(), error);
            }

            open.Remove(row);

            // Kept even when the stop comes now: a sent message is never sent again.
            await master.SaveChangesAsync(CancellationToken.None);
        }

        try
        {
            // Another instance may claim the rows once the lease ran out: the batch stops well before.
            await DeliverAsync(due, leased - LeaseMargin, SettleAsync, cancellationToken);
        }
        finally
        {
            if (open.Count > 0)
            {
                // Not tried (or not answered: the stop came while the server had it, so it may arrive twice — with the
                // same Message-ID): due again at once, no attempt counted.
                var back = time.GetUtcNow();
                foreach (var row in open)
                {
                    row.Release(back);
                }

                await master.SaveChangesAsync(CancellationToken.None);
                queue.Wake();
            }
        }

        return due.Count;
    }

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
    /// Logs messages given back because the lease of the batch is about to run out.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The lease of {Count} e-mail(s) runs out; they are given back for the next round")]
    private static partial void LogLeaseRunsOut(ILogger logger, int count);

    /// <summary>
    /// Logs a message refused for good.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The refusal.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server refused an e-mail for good")]
    private static partial void LogRefused(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a message refused for good by its recipient's server or a policy (the address is never logged).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="status">The reply code.</param>
    /// <param name="command">What was refused (the recipient, the message).</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server refused an e-mail for good ({Status}, {Command}); it is dropped")]
    private static partial void LogRefusedFor(ILogger logger, int status, MailKit.Net.Smtp.SmtpErrorCode command);

    /// <summary>
    /// Logs a refusal caused by the cabinet's own side (sign-in, sender address, protocol): no message is dropped.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="status">The reply code.</param>
    /// <param name="command">What was refused.</param>
    /// <param name="count">The messages kept for a later attempt.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The mail server refuses the cabinet's e-mails ({Status}, {Command}): check Email:* (the account, the sender address, the security); {Count} e-mail(s) are kept and tried again later")]
    private static partial void LogRefusedOurs(ILogger logger, int status, MailKit.Net.Smtp.SmtpErrorCode command, int count);

    /// <summary>
    /// Logs a failed round of sending.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A round of sending e-mails failed")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);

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
    /// Delivers messages: through the pickup folder or one SMTP connection, settling each as soon as its outcome is
    /// known.
    /// </summary>
    /// <param name="rows">The messages.</param>
    /// <param name="deadline">When the batch stops trying further messages (the lease is about to run out).</param>
    /// <param name="settle">Records the outcome of a message: <see langword="null"/> when it is done (sent, or refused
    /// for good), else the kind of failure of a message tried again later.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task DeliverAsync(List<OutboxEmail> rows, DateTimeOffset deadline, Func<OutboxEmail, string?, Task> settle, CancellationToken cancellationToken)
    {
        var settings = options.Value;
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
                await settle(row, null);
            }
        }

        if (settings.UsesPickupDirectory)
        {
            var folder = Path.GetFullPath(settings.PickupDirectory!, environment.ContentRootPath);
            Directory.CreateDirectory(folder);
            foreach (var (row, message) in messages)
            {
                var path = Path.Combine(folder, FormattableString.Invariant($"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.eml"));
                await ToMime(row.Id, message, settings).WriteToAsync(path, cancellationToken);
                await settle(row, null);
            }

            LogSent(logger, messages.Count);
            return;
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
            foreach (var (row, _) in messages)
            {
                await settle(row, exception.GetType().Name);
            }

            return;
        }

        var sent = 0;
        var stopped = false;
        for (var index = 0; index < messages.Count; index++)
        {
            if (time.GetUtcNow() >= deadline)
            {
                // The rest is given back for the next round (SendDueAsync).
                LogLeaseRunsOut(logger, messages.Count - index);
                break;
            }

            var (row, message) = messages[index];
            string? error = null;
            try
            {
                await client.SendAsync(new SendRequest(ToMime(row.Id, message, settings)), cancellationToken);
                sent++;
            }
            catch (SmtpCommandException exception)
            {
                // Review R4-V03: only a refusal of this message or its recipient drops it; one of the cabinet's own side
                // (its sign-in, sender, the protocol) would refuse every message, so the batch is kept for later.
                var status = (int)exception.StatusCode;
                switch (SmtpRefusals.Classify(exception))
                {
                    case SmtpRefusal.Permanent:
                        LogRefusedFor(logger, status, exception.ErrorCode);
                        break;

                    case SmtpRefusal.Transient:
                        error = $"{exception.GetType().Name} {status}";
                        break;

                    default:
                        LogRefusedOurs(logger, status, exception.ErrorCode, messages.Count - index);
                        foreach (var (rest, _) in messages.Skip(index))
                        {
                            await settle(rest, $"{exception.GetType().Name} {status}");
                        }

                        stopped = true;
                        break;
                }
            }
            catch (Exception exception) when (exception is ParseException or FormatException)
            {
                // An address that cannot be written: this message is dropped, the connection is still good.
                LogRefused(logger, exception);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                // The connection broke: this and the rest later.
                LogDeferred(logger, messages.Count - index, exception);
                foreach (var (rest, _) in messages.Skip(index))
                {
                    await settle(rest, exception.GetType().Name);
                }

                break;
            }

            if (stopped)
            {
                break;
            }

            await settle(row, error);
        }

        if (client.IsConnected)
        {
            await client.DisconnectAsync(quit: true, cancellationToken);
        }

        LogSent(logger, sent);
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
