using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeKit;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Sends the due e-mails of the master table <c>email_outbox</c> (written by <see cref="EmailOutbox"/>; woken by it, else every
/// few seconds)
/// over SMTP (MailKit), up to <see cref="BatchSize"/> through one connection. A sent message is deleted. One the server
/// refuses for good for that message or its recipient (<see cref="SmtpRefusals"/>: an unknown mailbox, a policy, a
/// malformed address) is dead (<see cref="OutboxEmail.Refused"/>), kept <see cref="EmailOptions.DeadRetentionDays"/> for the
/// operator's <c>email retry</c> (review R4-W02) — but the class of a refusal is decided per session, not per message
/// (review R4-V03): the same refusal (<see cref="SmtpRefusals.SameRefusal"/>) for <see cref="SameRefusalSpread"/> or more
/// different recipients of a session — different domains for a refusal about a mailbox — is the server refusing the
/// cabinet (a relay that refuses outside recipients, a policy against its sender), logged as an error, and each such
/// message is tried again later like a temporary refusal instead of being dropped; the session goes on, so a server that
/// refuses only some recipients for the cabinet's reason still takes the others. So is a refusal for good with which the
/// server closed a session that had delivered nothing (review R4-A02): nothing of the session tells the recipient's
/// refusal from the server's of the cabinet, and one message after another died, a minute apart. A temporary refusal tries the message
/// again later (<see cref="OutboxEmail.Failed"/>: a growing pause, at most <see cref="OutboxEmail.MaxAttempts"/>
/// attempts, then dead). A refusal of <c>RCPT TO</c>, <c>DATA</c> or the message — the server accepted the sender — is
/// always that message's, for good or for now, and holds no other (review R4-X01). So is a failure MailKit raises while the
/// session stays connected (review R4-Y01): an address it cannot write or one its SMTPUTF8 check refuses makes the
/// message dead at once (<see cref="IsUnsendable"/>), and anything else unforeseen counts an attempt for that message
/// alone, and the session goes on with the others once it answered a <c>NOOP</c> (review R4-Z04: it used to end, so a
/// failure that repeated opened a session per message). A failure of the session itself —
/// the connection, TLS, the greeting or the sign-in failing, <c>MAIL FROM</c> refused (for good or, review R4-Y03, for
/// now), the connection breaking — counts an
/// attempt only for the message it met (the first of the batch when the connection failed: a message that causes it
/// cannot hold the queue for ever) and puts every untried message of the batch off to that message's next attempt
/// without counting one, and no session is opened before then (review R4-W01: formerly every message of the batch lost
/// an attempt, so an outage or a wrong password of a day killed the whole queue) — unless the session already delivered
/// a message: the server works for the cabinet then, so the message that met the failure counts its attempt, the session
/// ends and the untried rest is due again at once, nothing paused (review R4-X01). A server that ends the session with its
/// refusal (a 421, or the connection closed after any answer) took nothing from the next message: it is not offered to
/// the closed connection and counts no attempt (review R4-Y03). When a refusal for good closed a session that had
/// delivered nothing, the rest waits for the next attempt of the refused message, like after any failure of the session
/// (review R4-B03: it waited a fixed minute, so a server that refuses the cabinet altogether got a session a minute), and
/// in the batches of this sender such a message goes after the others until it is sent or dead: a server that takes
/// another one first shows the refusal to be its recipient's, so addresses refused so hold the others for one pause
/// each and no longer. The pause ends at
/// its time or by the operator's sign
/// (reviews R4-X05, R4-A01, <see cref="IsPausedAsync"/>): once the waiting e-mails were resumed (<c>email resume</c>) or
/// a dead one brought back (<c>email retry</c>) — on any server —, the next round opens a session; nothing else ends it.
/// The signs a session knows are read before its batch is claimed (review R4-B03), so one given from then on ends the
/// pause that session begins. A batch is cut short for a message more urgent than the next one of it that became due
/// meanwhile (review R4-C06: a code queued in the middle of a batch waited for all fifty): it is looked for between
/// messages, at most once a second, and the rest is given back at once and follows it in the next batch; of two cuts in
/// a row the second first sends the <see cref="OldestInBatch"/> oldest of what it gives back, so the rest of the queue
/// still moves while codes keep coming (audit RATE-10).
/// A sender address that
/// is none (<c>Email:FromAddress</c>, which the start refuses) is a failure of every session, never a message's
/// (review R4-X06): everything waits, no attempt counted. The rows are claimed for a lease in one statement
/// (<c>FOR UPDATE SKIP LOCKED</c>, chosen once: review R4-A03), so two instances never send one message at once: a batch stops trying further messages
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
/// <param name="metrics">The cabinet's metrics: e-mails accepted and dead (none in a container without them).</param>
internal sealed partial class SmtpEmailSender(
    EmailQueue queue,
    IServiceScopeFactory scopes,
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    TimeProvider time,
    ILogger<SmtpEmailSender> logger,
    OdcMetrics? metrics = null) : BackgroundService
{
    /// <summary>
    /// The most messages sent through one connection.
    /// </summary>
    public const int BatchSize = 50;

    /// <summary>
    /// How many messages of a batch are simply the oldest waiting, whatever their priority (audit RATE-10): codes and
    /// security notices go first, but while they keep coming the rest still moves.
    /// </summary>
    internal const int OldestInBatch = 10;

    /// <summary>
    /// The fewest different recipients (for a refusal about a mailbox: domains) one refusal of a session must reach to be
    /// the server refusing the cabinet, not the recipients (review R4-V03).
    /// </summary>
    internal const int SameRefusalSpread = 2;

    /// <summary>
    /// How long claimed messages belong to the instance sending them.
    /// </summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The most messages remembered as refused for good by a session that showed nothing of whose refusal it was (review
    /// R4-B03); beyond it they are forgotten, which costs the others one pause at most.
    /// </summary>
    private const int UnprovenKept = 1000;

    /// <summary>
    /// How long before its lease runs out a batch stops trying further messages (another instance may claim them then).
    /// </summary>
    private static readonly TimeSpan LeaseMargin = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How often the table is looked at without a new message.
    /// </summary>
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(15);

    /// <summary>
    /// How far back a sender looks for the operator's signs (<see cref="EmailAdministration.SignsSinceAsync"/>): more than
    /// the clocks of two machines differ.
    /// </summary>
    private static readonly TimeSpan SignsWithin = TimeSpan.FromDays(1);

    /// <summary>
    /// How often, at most, a batch looks whether a more urgent message became due (review R4-C06): one read of the table
    /// a second, however fast the server takes the messages and however long the queue is.
    /// </summary>
    private static readonly TimeSpan UrgentCheck = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The messages whose refusal for good closed a session that had delivered nothing, while they wait for their next
    /// attempt (review R4-B03): nothing showed whose refusal it was, so in the batches of this sender they go after the
    /// others — once the server took one of those, the refusal is its recipient's. One leaves when it is sent or dead;
    /// at most <see cref="UnprovenKept"/> are remembered (one another process finished would stay for ever).
    /// </summary>
    private readonly HashSet<Guid> _unproven = [];

    /// <summary>
    /// When the dead messages were last cleared.
    /// </summary>
    private DateTimeOffset _cleared;

    /// <summary>
    /// The pause in force, if any: a failure of a session that delivered nothing (the connection, the sign-in,
    /// <c>MAIL FROM</c> refused, a refusal for good that closed it) put the batch off to the next attempt of the message
    /// it met (reviews R4-W01, R4-X01, R4-B03).
    /// </summary>
    private Pause? _pause;

    /// <summary>
    /// Whether the last batch cut short for a more urgent message gave everything back (review R4-C06): the next cut
    /// first sends the oldest of what it would give back, so the rest of the queue moves while codes keep coming.
    /// </summary>
    private bool _owesOldest;

    /// <summary>
    /// The sender of every e-mail (review R4-X06): the settings' address by the cabinet's rule of addresses, with its
    /// name.
    /// </summary>
    /// <param name="settings">The e-mail settings.</param>
    /// <returns>The sender, or <see langword="null"/> when <c>Email:FromAddress</c> is no plain address.</returns>
    internal static MailboxAddress? SenderOf(EmailOptions settings)
        => EmailAddress.NormalizeSender(string.IsNullOrWhiteSpace(settings.FromAddress) ? "no-reply@localhost" : settings.FromAddress) is { } address
            ? new MailboxAddress(settings.FromName, address)
            : null;

    /// <summary>
    /// Builds the MIME message.
    /// </summary>
    /// <param name="id">The message's row: its Message-ID, the same at every attempt (a message sent twice is one
    /// message to the mail programs; review R4-Q04).</param>
    /// <param name="message">The message.</param>
    /// <param name="sender">The sender (<see cref="SenderOf"/>).</param>
    /// <returns>The MIME message.</returns>
    internal static MimeMessage ToMime(Guid id, EmailMessage message, MailboxAddress sender)
    {
        var mime = new MimeMessage();
        mime.From.Add(sender);
        mime.MessageId = string.Create(CultureInfo.InvariantCulture, $"{id:N}@{DomainOf(sender.Address)}");
        mime.To.Add(new MailboxAddress(message.ToName, message.To));
        mime.Subject = message.Subject;

        // RFC 3834: an automatic message, so mail programs do not send out-of-office answers to it.
        mime.Headers.Add("Auto-Submitted", "auto-generated");
        if (message.UnsubscribeUrl is { } url && Uri.TryCreate(url, UriKind.Absolute, out var unsubscribe))
        {
            // RFC 2369 and RFC 8058: the mail program's own "unsubscribe" posts to the address. Written as it is: folded in
            // the middle of its token, some programs would read another address.
            var list = new Header("List-Unsubscribe", string.Empty);
            list.SetRawValue(Encoding.ASCII.GetBytes($" <{unsubscribe.AbsoluteUri}>\r\n"));
            mime.Headers.Add(list);
            mime.Headers.Add("List-Unsubscribe-Post", "List-Unsubscribe=One-Click");
        }

        mime.Body = new BodyBuilder { HtmlBody = message.Html, TextBody = message.Text }.ToMessageBody();
        return mime;
    }

    /// <summary>
    /// Sends one batch of due messages (claimed for a lease). The outcome of each message is saved as soon as the mail
    /// server answered it, so a stop in the middle of a batch sends nothing again that was sent; what the batch did not
    /// try (a stop, a lease about to run out, a more urgent message that became due: review R4-C06) is given back at once
    /// without counting an attempt (review R4-Q03). Nothing is tried while a failure of the session pauses the queue
    /// (review R4-W01).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many messages were due.</returns>
    internal async Task<int> SendDueAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        if (await IsPausedAsync(master, now, cancellationToken))
        {
            return 0;
        }

        // Nothing is due: one read of the index, and neither the signs are read nor a statement claims nothing.
        if (!await master.OutboxEmails.AnyAsync(e => e.FailedAt == null && e.NextAttemptAt <= now, cancellationToken))
        {
            return 0;
        }

        // The operator's signs known before the batch is claimed (reviews R4-A01, R4-B03): one given from now on — while
        // the batch is claimed, while the session fails — ends the pause this session begins. Read after the claim, a
        // sign given between the two counted as known, and the pause slept through it.
        var since = now - SignsWithin;
        var signs = new Signs(since, await EmailAdministration.SignsSinceAsync(master, since, cancellationToken));

        // One statement claims the due rows for a lease (no transaction held while the mail server answers): another
        // instance skips them, and a crash in the middle makes them due again only after the lease. The rows are chosen in
        // a materialized query, read once (review R4-A03): as "id IN (SELECT … FOR UPDATE SKIP LOCKED)" a plan may read it
        // again for every row, and each reading skips what the statement already claimed and takes the next ones, so one
        // batch took the whole queue. The most urgent come first (audit RATE-10), and a part of the
        // batch is the oldest of the others. RETURNING keeps no order (the queries' only choose the rows), so the batch is
        // sorted here, the urgent ones first too — after them all the messages whose refusal for good closed a session of
        // this sender that had delivered nothing (review R4-B03): once the server took another one, such a refusal is
        // its recipient's. The last error goes with the claim, which is how "email resume" tells a message put off from
        // a leased one (OutboxEmail.Waits).
        var leased = now + Lease;
        var claimed = await master.OutboxEmails.FromSql($"WITH urgent AS MATERIALIZED (SELECT id FROM email_outbox WHERE failed_at IS NULL AND next_attempt_at <= {now} ORDER BY priority, created_at, id LIMIT {BatchSize - OldestInBatch} FOR UPDATE SKIP LOCKED), oldest AS MATERIALIZED (SELECT id FROM email_outbox WHERE failed_at IS NULL AND next_attempt_at <= {now} AND id NOT IN (SELECT id FROM urgent) ORDER BY created_at, id LIMIT {OldestInBatch} FOR UPDATE SKIP LOCKED), batch AS MATERIALIZED (SELECT id FROM urgent UNION ALL SELECT id FROM oldest) UPDATE email_outbox AS e SET next_attempt_at = {leased}, last_error = NULL FROM batch WHERE e.id = batch.id RETURNING e.*")
            .ToListAsync(cancellationToken);
        var ranked = claimed.OrderBy(static r => r.Priority).ThenBy(static r => r.CreatedAt).ThenBy(static r => r.Id).ToList();
        if (ranked.Count == 0)
        {
            return 0;
        }

        var due = ranked.OrderBy(r => _unproven.Contains(r.Id)).ToList();
        var open = due.ToHashSet();

        // Whether a message more urgent than the next one of the batch is due and nobody took it (review R4-C06). Such a
        // one became due after the claim only when it is also more urgent than everything the urgent part of the batch
        // had room for: a claim that filled that part left behind what is as urgent as its last message or less, and for
        // those the batch is never cut — its oldest part is their share of it (audit RATE-10). The batch's own rows are
        // leased, so they never answer.
        var room = ranked.Count > BatchSize - OldestInBatch ? ranked[BatchSize - OldestInBatch - 1].Priority : int.MaxValue;
        Task<bool> AwaitedAsync(int priority)
        {
            var limit = Math.Min(priority, room);
            if (limit <= (int)EmailPriority.Security)
            {
                return Task.FromResult(false);
            }

            var at = time.GetUtcNow();
            return master.OutboxEmails.AnyAsync(e => e.FailedAt == null && e.NextAttemptAt <= at && e.Priority < limit, cancellationToken);
        }

        async Task SettleAsync(IReadOnlyList<OutboxEmail> rows, Action<OutboxEmail, DateTimeOffset>? change)
        {
            var at = time.GetUtcNow();
            foreach (var row in rows)
            {
                if (change is null)
                {
                    master.OutboxEmails.Remove(row);
                    _unproven.Remove(row.Id);
                }
                else
                {
                    var dead = row.FailedAt is not null;
                    change(row, at);
                    if (!dead && row.FailedAt is not null)
                    {
                        metrics?.RecordEmailDead();
                    }

                    if (row.FailedAt is not null)
                    {
                        _unproven.Remove(row.Id);
                    }
                }

                open.Remove(row);
            }

            // Kept even when the stop comes now: a sent message is never sent again.
            await master.SaveChangesAsync(CancellationToken.None);
        }

        try
        {
            // Another instance may claim the rows once the lease ran out: the batch stops well before.
            await DeliverAsync(due, leased - LeaseMargin, signs, SettleAsync, AwaitedAsync, cancellationToken);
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
                queue.WakeHere();
            }
        }

        return due.Count;
    }

    /// <summary>
    /// Deletes the messages dead for longer than <see cref="EmailOptions.DeadRetentionDays"/> (at most once an hour).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task ClearDeadAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (now - _cleared < TimeSpan.FromHours(1))
        {
            return;
        }

        _cleared = now;
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var before = now.AddDays(-options.Value.DeadRetentionDays);
        await master.OutboxEmails.Where(e => e.FailedAt != null && e.FailedAt < before).ExecuteDeleteAsync(cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsConfigured)
        {
            LogNotConfigured(logger);
        }
        else if (options.Value.UsesPickupDirectory && !environment.IsDevelopment())
        {
            // Security test of 2026-12-28, S11-05: the setting of a developer's machine left on a server people use.
            LogPickupDirectory(logger);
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
    /// Logs that the e-mails are written into a folder on a server that is no developer's machine.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Email:PickupDirectory is set: no e-mail reaches anybody, each is written into that folder as a file, the activation and confirmation codes among them, for whoever reads the folder. It is for development and trials only: remove the setting and configure Email:Host on a server people use (docs/DEPLOYMENT.md)")]
    private static partial void LogPickupDirectory(ILogger logger);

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
    /// Logs a batch cut short for a more urgent message that became due meanwhile (review R4-C06).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The messages given back for the next batch.</param>
    /// <param name="oldest">The oldest of the rest, which this batch still sends first.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "A more urgent e-mail became due: {Count} e-mail(s) of the batch are given back and follow it in the next one, after {Oldest} of the oldest of them went")]
    private static partial void LogCutShort(ILogger logger, int count, int oldest);

    /// <summary>
    /// Logs a message that can never be sent (it cannot be read or written).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "An e-mail can never be sent; it is kept as dead for the operator (email dead)")]
    private static partial void LogRefused(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a message refused for good by its recipient's server or a policy (the address is never logged).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="refusal">The refusal (the reply and enhanced status codes).</param>
    /// <param name="command">What was refused (the recipient, the message).</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server refused an e-mail for good ({Refusal}, {Command}); it is kept as dead for the operator (email dead)")]
    private static partial void LogRefusedFor(ILogger logger, string refusal, SmtpCommand command);

    /// <summary>
    /// Logs a refusal for good with which the server closed a session that had delivered nothing (review R4-A02).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="refusal">The refusal (the reply and enhanced status codes).</param>
    /// <param name="command">What was refused.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server refused an e-mail for good ({Refusal}, {Command}) and closed a session that had delivered nothing: nothing shows that it refuses the recipient and not the cabinet, so the e-mail is tried again later — check Email:* and the mail server if it repeats")]
    private static partial void LogRefusedAndClosed(ILogger logger, string refusal, SmtpCommand command);

    /// <summary>
    /// Logs a refusal of a transaction whose sender the server accepted, for now: this e-mail is tried again later, the
    /// others go on (review R4-X01).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="refusal">The refusal (the reply and enhanced status codes).</param>
    /// <param name="command">What was refused.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server refused an e-mail for now ({Refusal}, {Command}); it is tried again later")]
    private static partial void LogRefusedForNow(ILogger logger, string refusal, SmtpCommand command);

    /// <summary>
    /// Logs one refusal a session gave several recipients alike (review R4-V03): the server refuses the cabinet, not them.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="refusal">The refusal (the reply and enhanced status codes).</param>
    /// <param name="command">What was refused.</param>
    /// <param name="spread">The different recipients (or domains) refused alike.</param>
    /// <param name="count">The messages kept for a later attempt.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The mail server refused {Spread} different recipients alike ({Refusal}, {Command}): it refuses the cabinet (a relay that refuses outside recipients, a policy against the sender), not them — check Email:* and the mail server; {Count} e-mail(s) are kept and tried again later")]
    private static partial void LogRefusedAlike(ILogger logger, string refusal, SmtpCommand command, int spread, int count);

    /// <summary>
    /// Logs a refusal caused by the cabinet's own side before the sender was accepted (sender address, a sign-in
    /// demanded): no message is dropped.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="refusal">The refusal (the reply and enhanced status codes).</param>
    /// <param name="command">What was refused.</param>
    /// <param name="count">The untried messages put off with the one refused.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The mail server refuses the cabinet's e-mails ({Refusal}, {Command}): check Email:* (the account, the sender address, the security); the refused e-mail counts an attempt, {Count} untried e-mail(s) wait with it without counting one")]
    private static partial void LogRefusedOurs(ILogger logger, string refusal, SmtpCommand command, int count);

    /// <summary>
    /// Logs a temporary refusal before the sender was accepted (review R4-Y03): the session's, so no message is dropped
    /// and the batch waits for the next attempt of the one refused.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="refusal">The refusal (the reply and enhanced status codes).</param>
    /// <param name="command">What was refused.</param>
    /// <param name="count">The untried messages put off with the one refused.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server refuses e-mails for now ({Refusal}, {Command}) before it accepts the sender: the refused e-mail counts an attempt, {Count} untried e-mail(s) wait with it without counting one")]
    private static partial void LogRefusedForNowBeforeSender(ILogger logger, string refusal, SmtpCommand command, int count);

    /// <summary>
    /// Logs that the server ended the session with its refusal (review R4-Y03): the rest is not offered to it.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="refusal">The refusal (the reply and enhanced status codes), or what ended the session.</param>
    /// <param name="count">The untried messages, which count no attempt.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server ended the session ({Refusal}); {Count} untried e-mail(s) go in a later one, no attempt counted")]
    private static partial void LogSessionEnded(ILogger logger, string refusal, int count);

    /// <summary>
    /// Logs a sender address that is none (review R4-X06; the value is not logged).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The messages waiting.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Email:FromAddress is not a plain e-mail address (the sender's name belongs in Email:FromName): no e-mail can be sent, {Count} wait(s) without counting an attempt")]
    private static partial void LogSenderInvalid(ILogger logger, int count);

    /// <summary>
    /// Logs a pause the operator ended before its time (reviews R4-X05, R4-A01).
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The operator resumed the e-mails (email resume, email retry): the pause after a failure of the mail session ends")]
    private static partial void LogPauseLifted(ILogger logger);

    /// <summary>
    /// Logs a failure of one e-mail that left the session standing (reviews R4-Y01, R4-Z04): it is tried again later, the
    /// others go on.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "An e-mail failed while the session stayed open: it alone is tried again later")]
    private static partial void LogFailedAlone(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a refusal of the cabinet's side in a session that already delivered e-mails (review R4-X01): nothing is
    /// paused.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="refusal">The refusal (the reply and enhanced status codes).</param>
    /// <param name="command">What was refused.</param>
    /// <param name="sent">The e-mails the session delivered before.</param>
    /// <param name="count">The untried messages given back.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mail server refused the cabinet's e-mail ({Refusal}, {Command}) after it took {Sent} in the same session: the refused e-mail counts an attempt, {Count} untried e-mail(s) are due again at once")]
    private static partial void LogRefusedAfterDelivery(ILogger logger, string refusal, SmtpCommand command, int sent, int count);

    /// <summary>
    /// Logs a failed round of sending.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A round of sending e-mails failed")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);

    /// <summary>
    /// The domain of an address.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>What follows its last <c>@</c>.</returns>
    private static string DomainOf(string address) => address[(address.LastIndexOf('@') + 1)..];

    /// <summary>
    /// Tells whether a failure of sending a message means that this message can never go through this server: its
    /// address cannot be written (<see cref="ParseException"/>, <see cref="FormatException"/>) or the SMTPUTF8 check of
    /// MailKit refuses its internationalized address (<see cref="SmtpUtf8AddressException"/>: mixed scripts, an A-label
    /// domain beside a non-ASCII mailbox — review R4-Y01; only to a server that offers SMTPUTF8). MailKit raises each
    /// before sending a command, so the session stays good. A server without SMTPUTF8 is no such failure (review R4-Z04):
    /// MailKit gives it the address as it is and the server's own answer decides.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>Whether the message is dead.</returns>
    private static bool IsUnsendable(Exception exception)
        => exception is ParseException or FormatException or SmtpUtf8AddressException;

    /// <summary>
    /// Tells whether a failure may be one message's rather than the connection's (review R4-Y01): anything but a
    /// cancellation, a lack of memory, an I/O or protocol failure or a lost connection — those always end the session as
    /// a failure of the connection.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>Whether it is the message's when the session is still connected.</returns>
    private static bool IsMessageFailure(Exception exception)
        => exception is not (OperationCanceledException or OutOfMemoryException or IOException or System.Net.Sockets.SocketException or SmtpProtocolException or ServiceNotConnectedException or ObjectDisposedException);

    /// <summary>
    /// Asks the server whether the session still stands (<c>NOOP</c>). A server that answers the command with an error
    /// and keeps the connection answered all the same (review R4-B03: a relay that does not know <c>NOOP</c> or refuses
    /// it delayed the rest of the batch a minute though the session was fine); only a 421, with which it closes the
    /// session, or a connection that is gone is a failure.
    /// </summary>
    /// <param name="client">The session.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="null"/> when it does, else the kind of the failure.</returns>
    private static async Task<string?> FindProbeFailureAsync(SmtpClient client, CancellationToken cancellationToken)
    {
        try
        {
            await client.NoOpAsync(cancellationToken);
            return null;
        }
        catch (SmtpCommandException exception) when (client.IsConnected && (int)exception.StatusCode != 421)
        {
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            return exception.GetType().Name;
        }
    }

    /// <summary>
    /// Tells whether a failure of the session still holds the queue (review R4-X05): until the next attempt of the message
    /// it met, or until the operator's sign — an audit entry of <c>email resume</c> or <c>email retry</c>, given on any
    /// server, that was not there before the session (review R4-A01). The state of the rows ends no pause: an untried
    /// message another server put off looks, once its time has come, exactly like one the operator brought back, and
    /// every such row opened a session to a server known to refuse. Every paused server sees the entry, whichever of
    /// them takes the rows.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="now">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether no session may be opened.</returns>
    private async Task<bool> IsPausedAsync(MasterDbContext master, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_pause is not { } pause || now >= pause.Until)
        {
            _pause = null;
            return false;
        }

        if (!(await EmailAdministration.SignsSinceAsync(master, pause.Signs.Since, cancellationToken)).IsSubsetOf(pause.Signs.Known))
        {
            LogPauseLifted(logger);
            _pause = null;
            return false;
        }

        return true;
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
                    // A whole batch: more may be due.
                }

                await ClearDeadAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                LogRoundFailed(logger, exception);
            }
        }
    }

    /// <summary>
    /// Delivers messages: through the pickup folder or one SMTP connection, settling each as soon as its outcome is
    /// known (a refusal for good once the session showed whether it was the recipient's).
    /// </summary>
    /// <param name="rows">The messages.</param>
    /// <param name="deadline">When the batch stops trying further messages (the lease is about to run out).</param>
    /// <param name="signs">The operator's signs known before the session.</param>
    /// <param name="settle">Records the outcome of messages: <see langword="null"/> when they are sent (deleted), else the
    /// change of their state (a failed attempt, a refusal for good, a postponement).</param>
    /// <param name="awaited">Tells whether a message more urgent than one of the given priority became due since the
    /// batch was claimed (review R4-C06): the SMTP session then stops and leaves the rest untried.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task DeliverAsync(List<OutboxEmail> rows, DateTimeOffset deadline, Signs signs, Func<IReadOnlyList<OutboxEmail>, Action<OutboxEmail, DateTimeOffset>?, Task> settle, Func<int, Task<bool>> awaited, CancellationToken cancellationToken)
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
                // Unreadable (the keys were replaced): it can never be sent; the operator sees it among the dead.
                LogRefused(logger, exception);
                await settle([row], (r, now) => r.Refused(now, $"Unreadable: {exception.GetType().Name}"));
            }
        }

        if (messages.Count == 0)
        {
            return;
        }

        if (SenderOf(settings) is not { } sender)
        {
            // Review R4-X06: the start refuses such a setting; should one get here, every message would fail alike (it
            // was taken for a recipient's address that cannot be written, and each message died at once).
            LogSenderInvalid(logger, messages.Count);
            await PauseAsync([.. messages.Select(static m => m.Row)], time.GetUtcNow() + OutboxEmail.FirstPause, "Email:FromAddress");
            return;
        }

        if (settings.UsesPickupDirectory)
        {
            // The files hold codes: a folder the sender creates is the service account's alone (one that exists keeps
            // the rights its operator gave it).
            var folder = Path.GetFullPath(settings.PickupDirectory!, environment.ContentRootPath);
            DurableMoves.CreatePrivateFolder(folder);
            foreach (var (row, message) in messages)
            {
                var path = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.eml"));
                await ToMime(row.Id, message, sender).WriteToAsync(path, cancellationToken);
                await settle([row], null);
            }

            LogSent(logger, messages.Count);
            metrics?.RecordEmailsSent(messages.Count);
            return;
        }

        // Puts messages off without counting an attempt and opens no session before then (reviews R4-W01, R4-X05).
        async Task PauseAsync(IReadOnlyList<OutboxEmail> untried, DateTimeOffset until, string error)
        {
            await settle(untried, (r, _) => r.Postpone(until, error));
            _pause = new Pause(until, signs);
        }

        // A failure of the session itself is no message's fault (review R4-W01): the message it met counts an attempt —
        // so one that causes it cannot hold the queue for ever, and the pause grows with its attempts —, every untried
        // message of the batch waits for that attempt without counting one, and no session is opened before it. A
        // session that delivered a message showed that the server works for the cabinet (review R4-X01): nothing is
        // paused then — the message counts its attempt, the session ends, and the untried rest is given back at once
        // (SendDueAsync), so a server that keeps failing meets it again in a session that delivers nothing.
        async Task HoldAsync(OutboxEmail met, IEnumerable<OutboxEmail> untried, string error, int delivered)
        {
            await settle([met], (r, now) => r.Failed(now, error));
            if (delivered > 0)
            {
                return;
            }

            var until = met.FailedAt is null ? met.NextAttemptAt : time.GetUtcNow() + OutboxEmail.FirstPause;
            await PauseAsync([.. untried], until, error);
        }

        // The server ended the session (review R4-Y03): the untried messages met nothing, so none of them
        // is offered to the closed connection — the next one counted an attempt for it — and none counts one. After a
        // delivery they are due again at once (SendDueAsync), else they wait: for the next attempt of the message whose
        // refusal for good closed the session (review R4-B03: a pause that grows with its attempts, as HoldAsync's —
        // a fixed minute gave a server that refuses the cabinet altogether a session a minute), a minute when no message
        // stands for the end (a probe that failed) or that one is dead.
        async Task EndedAsync(IReadOnlyList<OutboxEmail> untried, string error, int delivered, OutboxEmail? met = null)
        {
            LogSessionEnded(logger, error, untried.Count);
            if (delivered == 0 && untried.Count > 0)
            {
                var until = met is { FailedAt: null } ? met.NextAttemptAt : time.GetUtcNow() + OutboxEmail.FirstPause;
                await PauseAsync(untried, until, error);
            }
        }

        // A refusal of the cabinet's side or of the session before the sender was accepted (MAIL FROM refused for good or
        // for now — review R4-Y03 —, a sign-in demanded there).
        async Task RefusedOursAsync(OutboxEmail met, IEnumerable<OutboxEmail> untried, string error, SmtpCommand command, int code, int left, int delivered)
        {
            if (delivered > 0)
            {
                LogRefusedAfterDelivery(logger, error, command, delivered, left);
            }
            else if (code is >= 400 and <= 499)
            {
                LogRefusedForNowBeforeSender(logger, error, command, left);
            }
            else
            {
                LogRefusedOurs(logger, error, command, left);
            }

            await HoldAsync(met, untried, error, delivered);
        }

        using var client = new SmtpClient();
        using var trust = new SmtpTrust();
        try
        {
            trust.Pin(client, settings.CertificateAuthorityPath);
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
            await HoldAsync(messages[0].Row, messages.Skip(1).Select(static m => m.Row), exception.GetType().Name, 0);
            return;
        }

        var sent = 0;
        var whole = true;
        var looked = time.GetUtcNow();
        HashSet<OutboxEmail>? owed = null;
        List<Refusal> refused = [];
        for (var index = 0; index < messages.Count; index++)
        {
            var at = time.GetUtcNow();
            if (at >= deadline)
            {
                // The rest is given back for the next round (SendDueAsync).
                LogLeaseRunsOut(logger, messages.Count - index);
                whole = false;
                break;
            }

            var (row, message) = messages[index];

            // Review R4-E04: with refusals for good and nothing delivered yet, the session has not shown whose they are. Cut
            // here, it would judge by one refusal and drop the first message of a server that refuses the cabinet.
            var undecided = sent == 0 && refused.Count > 0;
            if (owed is null && index > 0 && !undecided && at - looked >= UrgentCheck)
            {
                // Review R4-C06: a message more urgent than this one became due since the batch was claimed (a code
                // somebody waits for). The rest is given back at once (SendDueAsync) and follows it in the next batch,
                // which takes the most urgent first. Of two cuts in a row the second first sends the oldest of what it
                // would give back (audit RATE-10): while codes keep coming, the others still move.
                looked = at;
                if (await awaited(row.Priority))
                {
                    whole = false;
                    if (!_owesOldest)
                    {
                        _owesOldest = true;
                        LogCutShort(logger, messages.Count - index, 0);
                        break;
                    }

                    _owesOldest = false;
                    owed = [.. messages.Skip(index).Select(static m => m.Row).OrderBy(static r => r.CreatedAt).ThenBy(static r => r.Id).Take(OldestInBatch)];
                    LogCutShort(logger, messages.Count - index - owed.Count, owed.Count);
                }
            }

            if (owed is not null && !owed.Contains(row))
            {
                // Given back with the cut: only the oldest of the rest still go.
                continue;
            }

            var untried = messages.Skip(index + 1).Select(static m => m.Row);
            var stopped = false;
            try
            {
                await client.SendAsync(new SendRequest(ToMime(row.Id, message, sender)), cancellationToken);
                sent++;
                await settle([row], null);
            }
            catch (SmtpCommandException exception)
            {
                // Review R4-V03: only a refusal of this message or its recipient drops it — and only once the session
                // showed that it refused nobody else alike. Review R4-X01: once the server accepted the sender, every
                // refusal is this message's (for good or for now) and the others go on; only MAIL FROM refused is the
                // cabinet's side, which would refuse every message, so the batch waits for a later attempt.
                var error = SmtpRefusals.Describe(exception);
                var command = SmtpRefusals.CommandOf(exception);

                // Review R4-Y03: the server closes the session with this answer (421, RFC 5321 §3.8, or MailKit found the
                // connection gone as it reset the transaction).
                var closed = (int)exception.StatusCode == 421 || !client.IsConnected;
                switch (SmtpRefusals.Classify(exception))
                {
                    case SmtpRefusal.Permanent:
                        var (key, mailbox) = SmtpRefusals.SameRefusal(exception);
                        var unproven = closed && sent == 0;
                        refused.Add(new Refusal(row, key, mailbox ? DomainOf(message.To) : message.To, error, command, unproven));
                        if (unproven)
                        {
                            // Review R4-B03: nothing shows whose refusal it is, so the session is judged now — this
                            // message counts its attempt — and the rest waits for its next attempt, not a fixed minute.
                            // In this sender's next batches it goes after the others (SendDueAsync): a server that
                            // takes another message first shows the refusal to be the recipient's, and one that
                            // refuses the cabinet altogether meets each message once, then the first of them again
                            // and again, after its growing pause.
                            await JudgeAsync(refused, settle);
                            refused.Clear();
                            if (row.FailedAt is null)
                            {
                                if (_unproven.Count >= UnprovenKept)
                                {
                                    _unproven.Clear();
                                }

                                _unproven.Add(row.Id);
                            }

                            await EndedAsync([.. untried], error, sent, row);
                            stopped = true;
                        }
                        else if (closed)
                        {
                            await EndedAsync([.. untried], error, sent);
                            stopped = true;
                        }

                        break;

                    case not SmtpRefusal.Permanent when (int)exception.StatusCode == 421 && sent > 0:
                        // The session had its share of messages (or the server goes down): this one is due again at once
                        // with the rest. It cannot go round for ever: a session that delivers nothing counts its attempt.
                        await EndedAsync([row, .. untried], error, sent);
                        stopped = true;
                        break;

                    case SmtpRefusal.Transient when closed:
                        LogSessionEnded(logger, error, messages.Count - index - 1);
                        await HoldAsync(row, untried, error, sent);
                        stopped = true;
                        break;

                    case SmtpRefusal.Transient:
                        LogRefusedForNow(logger, error, command);
                        await settle([row], (r, now) => r.Failed(now, error));
                        break;

                    default:
                        await RefusedOursAsync(row, untried, error, command, (int)exception.StatusCode, messages.Count - index - 1, sent);
                        stopped = true;
                        break;
                }
            }
            catch (SmtpServiceNotAuthenticatedException exception)
            {
                // The server demands a sign-in (530): the cabinet's side at MAIL FROM; to a transaction whose sender it
                // accepted, a refusal of that message for now (review R4-X01: no address causes it, nothing waits).
                var error = SmtpRefusals.Describe(exception);
                if (SmtpRefusals.Classify(exception) == SmtpRefusal.Ours)
                {
                    await RefusedOursAsync(row, untried, error, exception.Command, (int)exception.StatusCode, messages.Count - index - 1, sent);
                    stopped = true;
                }
                else
                {
                    LogRefusedForNow(logger, error, exception.Command);
                    stopped = !client.IsConnected;
                    if (stopped)
                    {
                        // Review R4-Y03: the server closed the session with this answer.
                        await HoldAsync(row, untried, error, sent);
                    }
                    else
                    {
                        await settle([row], (r, now) => r.Failed(now, error));
                    }
                }
            }
            catch (Exception exception) when (IsUnsendable(exception))
            {
                // An address that cannot be written or that the SMTPUTF8 check of MailKit refuses, before any command
                // (review R4-Y01): this message can never go, the connection is still good and the others go on.
                LogRefused(logger, exception);
                var error = exception is SmtpUtf8AddressException utf8 ? string.Create(CultureInfo.InvariantCulture, $"{nameof(SmtpUtf8AddressException)} {utf8.Error}") : exception.GetType().Name;
                await settle([row], (r, now) => r.Refused(now, error));
            }
            catch (Exception exception) when (IsMessageFailure(exception) && client.IsConnected)
            {
                // Review R4-Y01: a failure that left the session standing is no failure of the connection, so it holds no
                // other message: this one counts an attempt (tried again after its pause). MailKit raises it before any
                // command of the message (it closes the connection on any other), so the session goes on with the others
                // once the server answers a NOOP (review R4-Z04); ended here, a failure that repeats cost a session each.
                LogFailedAlone(logger, exception);
                await settle([row], (r, now) => r.Failed(now, exception.GetType().Name));
                if (await FindProbeFailureAsync(client, cancellationToken) is { } failure)
                {
                    await EndedAsync([.. untried], failure, sent);
                    stopped = true;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                // The connection broke: this message counts an attempt, the rest waits for it — or, after a delivery of
                // this session, is due again at once (review R4-X01).
                LogDeferred(logger, messages.Count - index, exception);
                await HoldAsync(row, untried, exception.GetType().Name, sent);
                stopped = true;
            }

            if (stopped)
            {
                whole = false;
                break;
            }
        }

        if (whole)
        {
            // Everything of the batch was tried, its oldest part too: no cut owes the rest of the queue anything.
            _owesOldest = false;
        }

        await JudgeAsync(refused, settle);
        if (client.IsConnected)
        {
            await client.DisconnectAsync(quit: true, cancellationToken);
        }

        LogSent(logger, sent);
        metrics?.RecordEmailsSent(sent);
    }

    /// <summary>
    /// Settles the refusals for good of a session (review R4-V03): one refusal that reached
    /// <see cref="SameRefusalSpread"/> or more different recipients (domains, for a refusal about a mailbox) is the server
    /// refusing the cabinet — logged as an error, and each of its messages tried again later like a temporary refusal (an
    /// attempt counted: it was tried; after <see cref="OutboxEmail.MaxAttempts"/> it is dead for the operator) —, and so is
    /// one with which the server closed a session that had delivered nothing (review R4-A02: <see cref="Refusal.Unproven"/>);
    /// any other is its recipient's, and its message is dead at once.
    /// </summary>
    /// <param name="refused">The refusals for good of the session.</param>
    /// <param name="settle">Records the outcome of messages.</param>
    /// <returns>A task.</returns>
    private async Task JudgeAsync(List<Refusal> refused, Func<IReadOnlyList<OutboxEmail>, Action<OutboxEmail, DateTimeOffset>?, Task> settle)
    {
        foreach (var alike in refused.GroupBy(static r => r.Key))
        {
            var first = alike.First();
            var spread = alike.Select(static r => r.Recipient).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (spread >= SameRefusalSpread)
            {
                LogRefusedAlike(logger, first.Error, first.Command, spread, alike.Count());
                await settle([.. alike.Select(static r => r.Row)], (r, now) => r.Failed(now, first.Error));
                continue;
            }

            foreach (var refusal in alike)
            {
                if (refusal.Unproven)
                {
                    LogRefusedAndClosed(logger, refusal.Error, refusal.Command);
                    await settle([refusal.Row], (r, now) => r.Failed(now, refusal.Error));
                }
                else
                {
                    LogRefusedFor(logger, refusal.Error, refusal.Command);
                    await settle([refusal.Row], (r, now) => r.Refused(now, refusal.Error));
                }
            }
        }
    }

    /// <summary>
    /// The operator's signs (<see cref="EmailAdministration.SignsSinceAsync"/>) there were before a session.
    /// </summary>
    /// <param name="Since">The moment they were read from.</param>
    /// <param name="Known">Their identifiers.</param>
    private sealed record Signs(DateTimeOffset Since, HashSet<Guid> Known);

    /// <summary>
    /// A pause after a failure of the session (<see cref="IsPausedAsync"/>).
    /// </summary>
    /// <param name="Until">Until when no session is opened.</param>
    /// <param name="Signs">The operator's signs known before the session that failed: another one ends the pause.</param>
    private sealed record Pause(DateTimeOffset Until, Signs Signs);

    /// <summary>
    /// A refusal for good of a session, settled when the session showed whether it was the recipient's.
    /// </summary>
    /// <param name="Row">The message.</param>
    /// <param name="Key">What makes two refusals the same (<see cref="SmtpRefusals.SameRefusal"/>).</param>
    /// <param name="Recipient">Who was refused: the address, or its domain for a refusal about a mailbox.</param>
    /// <param name="Error">The description kept with the message.</param>
    /// <param name="Command">What was refused.</param>
    /// <param name="Unproven">Whether the server closed the session with it before the session delivered anything, so
    /// nothing shows whose refusal it is (review R4-A02).</param>
    private sealed record Refusal(OutboxEmail Row, string Key, string Recipient, string Error, SmtpCommand Command, bool Unproven);
}
