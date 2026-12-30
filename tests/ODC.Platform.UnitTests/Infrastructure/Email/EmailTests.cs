using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using MimeKit;
using Npgsql;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.UnitTests.Infrastructure.Email;

/// <summary>
/// The e-mail outbox (a message is a row of <c>email_outbox</c> before the request answers: with the save of the change
/// or in a save of its own; nothing is stored without settings) and the background sender writing to a pickup directory
/// (what developers and the activation tests read) or a plain SMTP server.
/// </summary>
/// <param name="database">The test databases of the class (the sender claims queued e-mails with PostgreSQL's
/// <c>FOR UPDATE SKIP LOCKED</c>).</param>
public sealed partial class EmailTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The content root of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task Without_a_server_or_sender_address_e_mail_is_off_and_nothing_is_stored()
    {
        database.Reset();
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var outbox = Outbox(scope, new EmailOptions { Host = "smtp.example.com" });

        outbox.Enqueue(Message("a@example.com"));
        await scope.ServiceProvider.GetRequiredService<MasterDbContext>().SaveChangesAsync(Token);
        await outbox.SendAsync([Message("b@example.com")], Token);

        Assert.False(outbox.IsEnabled);
        Assert.Empty(await StoredAsync(services));
    }

    [Theory]
    [InlineData("smtp.example.com", "cabinet@example.com", null, true)]
    [InlineData(null, null, "mail", true)]
    [InlineData(" ", "cabinet@example.com", null, false)]
    [InlineData("smtp.example.com", " ", null, false)]
    [InlineData(null, null, " ", false)]
    public async Task E_mail_is_on_with_a_server_and_sender_or_a_pickup_directory(string? host, string? from, string? pickup, bool enabled)
    {
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();

        Assert.Equal(enabled, Outbox(scope, new EmailOptions { Host = host, FromAddress = from, PickupDirectory = pickup }).IsEnabled);
    }

    [Fact]
    public async Task An_enqueued_message_is_written_by_the_save_of_the_change_and_wakes_the_sender()
    {
        database.Reset();
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var outbox = Outbox(scope, Pickup());

        outbox.Enqueue(Message("a@example.com"));
        Assert.Empty(await StoredAsync(services));

        master.UnitTypes.Add(new UnitType("dept", "Відділ", isOrganization: false));
        await master.SaveChangesAsync(Token);

        Assert.Single(await StoredAsync(services));
        Assert.True(await Woken(services));
    }

    [Fact]
    public async Task A_message_saved_in_a_transaction_of_the_caller_wakes_the_sender_only_after_the_commit()
    {
        // The audit chain made the commit after a save slower: a sender woken at the save looked before the commit, found
        // nothing and slept until its next round.
        database.Reset();
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var outbox = Outbox(scope, Pickup());

        await using (var transaction = await master.Database.BeginTransactionAsync(Token))
        {
            outbox.Enqueue(Message("a@example.com"));
            master.UnitTypes.Add(new UnitType("dept", "Відділ", isOrganization: false));
            await master.SaveChangesAsync(Token);
            Assert.False(await Woken(services));
            await transaction.CommitAsync(Token);
        }

        Assert.True(await Woken(services));
        Assert.Single(await StoredAsync(services));
    }

    [Fact]
    public async Task A_discarded_message_is_not_written_by_the_next_save()
    {
        // Review R4-Q03: a notice queued with a change that was then refused must not go out with a later save.
        database.Reset();
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var outbox = Outbox(scope, Pickup());

        outbox.Enqueue(Message("a@example.com"));
        outbox.Discard();
        master.UnitTypes.Add(new UnitType("dept", "Відділ", isOrganization: false));
        await master.SaveChangesAsync(Token);
        Assert.Empty(await StoredAsync(services));

        // What is queued after the discard goes with the next save as usual.
        outbox.Enqueue(Message("b@example.com"));
        master.UnitTypes.Add(new UnitType("unit", "Підрозділ", isOrganization: false));
        await master.SaveChangesAsync(Token);
        Assert.Equal("b@example.com", services.GetRequiredService<EmailQueue>().Open(Assert.Single(await StoredAsync(services)).Payload).To);
    }

    [Fact]
    public async Task An_enqueued_message_of_a_change_that_is_never_saved_is_never_sent()
    {
        database.Reset();
        await using var services = Services();
        await using (var scope = services.CreateAsyncScope())
        {
            Outbox(scope, Pickup()).Enqueue(Message("a@example.com"));
        }

        Assert.Empty(await StoredAsync(services));
    }

    [Fact]
    public async Task Sent_messages_are_stored_before_the_call_returns_without_the_callers_changes()
    {
        database.Reset();
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        master.UnitTypes.Add(new UnitType("dept", "Відділ", isOrganization: false));

        await Outbox(scope, Pickup()).SendAsync([Message("a@example.com"), Message("b@example.com")], Token);

        var queue = services.GetRequiredService<EmailQueue>();
        Assert.Equal(["a@example.com", "b@example.com"], (await StoredAsync(services)).Select(row => queue.Open(row.Payload).To).Order(StringComparer.Ordinal));
        Assert.Equal(0, await master.UnitTypes.AsNoTracking().CountAsync(Token));
        Assert.True(await Woken(services));
    }

    [Fact]
    public async Task A_thousand_invitations_of_an_import_are_stored_in_one_save()
    {
        database.Reset();
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();

        await Outbox(scope, Pickup()).SendAsync([.. Enumerable.Range(0, 1_000).Select(static i => Message($"{i}@example.com"))], Token);

        Assert.Equal(1_000, (await StoredAsync(services)).Count);
    }

    [Fact]
    public async Task A_stored_message_is_encrypted_at_rest()
    {
        database.Reset();
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var message = Message("a@example.com") with { Text = "Код активації 123456" };

        await Outbox(scope, Pickup()).SendAsync([message], Token);

        var row = Assert.Single(await StoredAsync(services));
        Assert.DoesNotContain("123456", Encoding.UTF8.GetString(row.Payload), StringComparison.Ordinal);
        Assert.Equal(message, services.GetRequiredService<EmailQueue>().Open(row.Payload));
    }

    [Fact]
    public async Task A_null_message_is_a_programming_error()
    {
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();

        Assert.Throws<ArgumentNullException>(() => Outbox(scope, Pickup()).Enqueue(null!));
    }

    [Fact]
    public async Task The_sender_writes_each_message_as_an_automatic_e_mail_into_the_pickup_directory()
    {
        var options = Pickup();
        options.FromAddress = "cabinet@example.com";
        options.FromName = "Кабінет";

        var files = await SendAsync(options, new EmailMessage("ivan@example.com", "Іван Петренко", "Код активації", "<p>Код: <b>123456</b></p>", "Код: 123456"), Message("olena@example.com"));

        var messages = files.Select(static f => MimeMessage.Load(f, Token)).ToList();
        var first = messages.Single(static m => m.To.Mailboxes.Single().Address == "ivan@example.com");
        Assert.Equal("Іван Петренко", first.To.Mailboxes.Single().Name);
        Assert.Equal("cabinet@example.com", first.From.Mailboxes.Single().Address);
        Assert.Equal("Кабінет", first.From.Mailboxes.Single().Name);
        Assert.Equal("Код активації", first.Subject);
        Assert.Equal("auto-generated", first.Headers["Auto-Submitted"]);
        Assert.Contains("<b>123456</b>", first.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Код: 123456", first.TextBody, StringComparison.Ordinal);
        Assert.All(files, static f => Assert.Matches(@"^\d{8}-\d{6}-\d{3}-[0-9a-f]{32}\.eml$", Path.GetFileName(f)));
    }

    [Fact]
    public async Task Without_a_sender_address_the_pickup_e_mail_comes_from_no_reply()
    {
        var file = Assert.Single(await SendAsync(Pickup(), Message("a@example.com")));

        Assert.Equal("no-reply@localhost", MimeMessage.Load(file, Token).From.Mailboxes.Single().Address);
    }

    [Fact]
    public async Task A_relative_pickup_directory_is_resolved_against_the_content_root()
    {
        var file = Assert.Single(await SendAsync(Pickup(), Message("a@example.com")));

        Assert.StartsWith(Path.Combine(_folder.Path, "mail"), file, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_message_is_sent_kept_for_a_later_attempt_or_dropped_by_the_answer_of_the_mail_server()
    {
        await using var server = new FakeSmtpServer();
        var options = Smtp(server.Port);
        options.UserName = "cabinet";
        options.Password = "secret";

        var left = await RunUntilAsync(options, static rows => rows.Count == 2 && rows.All(static r => r.Attempts > 0), "the e-mails refused left", Message("ok@example.com"), Message("later@example.com"), Message("never@example.com"));

        // Sent: gone; refused for now (4xx): kept with its error and a pause; refused for good (5xx): dead, kept for the
        // operator's "email retry" (review R4-W02).
        var later = Assert.Single(left, static r => r.FailedAt is null);
        Assert.Equal((1, "SmtpCommandException 450 4.2.1"), (later.Attempts, later.LastError));
        Assert.True(later.NextAttemptAt > DateTimeOffset.UtcNow);
        var never = Assert.Single(left, static r => r.FailedAt is not null);
        Assert.Equal((1, "SmtpCommandException 550 5.1.1"), (never.Attempts, never.LastError));
        Assert.Equal(["ok@example.com"], server.Delivered);
        Assert.Contains(server.Commands, static c => c.StartsWith("AUTH PLAIN", StringComparison.Ordinal));
        Assert.Contains(server.Commands, static c => c == "QUIT");
    }

    [Fact]
    public async Task A_full_mailbox_keeps_its_message_for_a_later_attempt_while_the_others_go()
    {
        // Review R4-V03: a 5xx answer is no permanent refusal by itself (552 5.2.2: the mailbox is full for now).
        await using var server = new FakeSmtpServer();

        var left = await RunUntilAsync(Smtp(server.Port), static rows => rows is [{ Attempts: > 0 }], "the e-mail to the full mailbox left", Message("ok@example.com"), Message("full@example.com"));

        Assert.Equal((1, "SmtpCommandException 552 5.2.2"), (Assert.Single(left).Attempts, left[0].LastError));
        Assert.Equal(["ok@example.com"], server.Delivered);
    }

    [Fact]
    public async Task A_refusal_of_the_cabinets_own_sender_or_sign_in_drops_no_message()
    {
        // Review R4-V03: the server refuses the cabinet itself (530 5.7.0 at MAIL FROM) — every message would be refused
        // alike, so none is dropped, activation codes included: the whole batch waits for its next attempt. Review
        // R4-W01: only the message that met the refusal counts an attempt; the untried ones wait with it.
        await using var server = new FakeSmtpServer { SenderRefusal = "530 5.7.0 Authentication required" };

        // The three are queued in one save (the same moment): which one the batch met first is not this test's matter.
        var left = await RunUntilAsync(Smtp(server.Port), static rows => rows.Count == 3 && rows.Any(static r => r.Attempts > 0) && NoneLeased(rows), "every e-mail kept", Message("a@example.com"), Message("never@example.com"), Message("c@example.com"));

        // MailKit reports a 530 at MAIL FROM as its own exception (the server wants a sign-in), not as a refused command.
        var met = Assert.Single(left, static r => r.Attempts > 0);
        Assert.Equal((1, "SmtpServiceNotAuthenticatedException 530 5.7.0", (DateTimeOffset?)null), (met.Attempts, met.LastError, met.FailedAt));
        Assert.All(left.Where(r => r.Id != met.Id), r => Assert.Equal((0, (DateTimeOffset?)null, met.NextAttemptAt), (r.Attempts, r.FailedAt, r.NextAttemptAt)));
        Assert.Empty(server.Delivered);
    }

    [Fact]
    public async Task A_mail_server_that_cannot_be_reached_keeps_every_message_for_a_later_attempt()
    {
        // Review R4-W01: a connection that fails is no message's fault — the first counts an attempt, the rest waits.
        var left = await RunUntilAsync(Smtp(ClosedPort()), static rows => rows.Count == 2 && rows.Any(static r => r.Attempts > 0) && NoneLeased(rows), "both e-mails deferred", Message("a@example.com"), Message("b@example.com"));

        var met = Assert.Single(left, static r => r.Attempts > 0);
        var untried = Assert.Single(left, static r => r.Attempts == 0);
        Assert.Equal((1, "SocketException"), (met.Attempts, met.LastError));
        Assert.Equal(("SocketException", met.NextAttemptAt), (untried.LastError, untried.NextAttemptAt));
    }

    [Fact]
    public async Task A_refusal_of_the_cabinets_side_counts_an_attempt_only_for_the_message_it_met_and_pauses_the_queue()
    {
        // Review R4-W01: a refusal of the cabinet's sender took an attempt from every message of the batch, so a wrong
        // setting of a day killed the whole queue. Now the message that met it counts one, the untried ones wait for its
        // next attempt without counting one, and no session is opened before then — not even for a new message.
        database.Reset();
        await using var server = new FakeSmtpServer { SenderRefusal = "550 5.1.0 Sender address rejected" };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"), Message("b@example.com"), Message("c@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(3, await sender.SendDueAsync(Token));

        var held = await StoredAsync(services);
        var until = clock.GetUtcNow() + TimeSpan.FromMinutes(1);
        Assert.Equal((1, "SmtpCommandException 550 5.1.0", until), (held[0].Attempts, held[0].LastError, held[0].NextAttemptAt));
        Assert.All(held.Skip(1), r => Assert.Equal((0, (string?)"SmtpCommandException 550 5.1.0", until, (DateTimeOffset?)null), (r.Attempts, r.LastError, r.NextAttemptAt, r.FailedAt)));

        // A new message during the pause waits for it: no connection is opened.
        await QueueAsync(services, Smtp(server.Port), clock, Message("d@example.com"));
        var greetings = server.Commands.Count(static c => c.StartsWith("EHLO", StringComparison.Ordinal));
        Assert.Equal(0, await sender.SendDueAsync(Token));
        Assert.Equal(greetings, server.Commands.Count(static c => c.StartsWith("EHLO", StringComparison.Ordinal)));

        // Once the settings are right and the pause is over, everything goes, oldest first.
        server.SenderRefusal = null;
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(4, await sender.SendDueAsync(Token));
        Assert.Equal(["a@example.com", "b@example.com", "c@example.com", "d@example.com"], server.Delivered);
        Assert.Empty(await StoredAsync(services));
    }

    [Fact]
    public async Task A_temporary_refusal_of_the_sender_counts_an_attempt_only_for_the_message_it_met()
    {
        // Review R4-Y03: a 4xx answer to MAIL FROM was classified as one message's for now, so every message of the
        // batch met it and counted an attempt (ten rounds of a busy server killed the queue). It is the session's: the
        // message that met it counts one, the untried ones wait for its next attempt without counting one.
        database.Reset();
        await using var server = new FakeSmtpServer { SenderRefusal = "451 4.3.2 System not accepting network messages" };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"), Message("b@example.com"), Message("c@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(3, await sender.SendDueAsync(Token));

        var held = await StoredAsync(services);
        var until = clock.GetUtcNow() + TimeSpan.FromMinutes(1);
        Assert.Equal((1, "SmtpCommandException 451 4.3.2", until), (held[0].Attempts, held[0].LastError, held[0].NextAttemptAt));
        Assert.All(held.Skip(1), r => Assert.Equal((0, (string?)"SmtpCommandException 451 4.3.2", until, (DateTimeOffset?)null), (r.Attempts, r.LastError, r.NextAttemptAt, r.FailedAt)));
        Assert.Equal(1, server.Commands.Count(static c => c.StartsWith("MAIL", StringComparison.Ordinal)));

        // No session before the pause is over; then everything goes.
        Assert.Equal(0, await sender.SendDueAsync(Token));
        server.SenderRefusal = null;
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(3, await sender.SendDueAsync(Token));
        Assert.Equal(["a@example.com", "b@example.com", "c@example.com"], server.Delivered);
    }

    [Fact]
    public async Task A_temporary_refusal_of_the_sender_after_a_delivery_pauses_nothing()
    {
        // Review R4-Y03 with R4-X01: the server took a message of this session, so it works for the cabinet: the message
        // that met the refusal counts its attempt and the untried rest is due again at once.
        database.Reset();
        await using var server = new FakeSmtpServer { SenderRefusal = "452 4.3.1 Insufficient system storage", SenderRefusalAfter = 1 };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"), Message("b@example.com"), Message("c@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        await sender.SendDueAsync(Token);

        Assert.Equal(["a@example.com"], server.Delivered);
        var left = await StoredAsync(services);
        Assert.Equal((1, "SmtpCommandException 452 4.3.1"), (left[0].Attempts, left[0].LastError));
        Assert.Equal((0, clock.GetUtcNow()), (left[1].Attempts, left[1].NextAttemptAt));
    }

    [Fact]
    public async Task An_address_the_smtputf8_check_refuses_is_dead_alone_while_the_other_mail_goes()
    {
        // Review R4-Y01: with SMTPUTF8 announced MailKit checks an internationalized address before any command and
        // throws SmtpUtf8AddressException (mixed scripts, an A-label domain beside a Cyrillic mailbox). The sender took
        // it for a broken connection: nothing of the batch went and the whole queue was paused. The session is still
        // good: the message is dead, the others go and nothing waits.
        database.Reset();
        await using var server = new FakeSmtpServer { Utf8 = true };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("éі@example.com"), Message("і@xn--80a.com"), Message("a@example.com"), Message("й@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        await sender.SendDueAsync(Token);

        Assert.Equal(["a@example.com", "й@example.com"], server.Delivered);
        var dead = await StoredAsync(services);
        Assert.Equal(2, dead.Count);
        Assert.All(dead, static r => Assert.NotNull(r.FailedAt));
        Assert.All(dead, static r => Assert.StartsWith("SmtpUtf8AddressException ", r.LastError, StringComparison.Ordinal));

        // Nothing is paused: a new message goes in the next round.
        await QueueAsync(services, Smtp(server.Port), clock, Message("b@example.com"));
        await sender.SendDueAsync(Token);
        Assert.Equal("b@example.com", server.Delivered[^1]);
    }

    [Fact]
    public async Task A_failed_sign_in_counts_an_attempt_only_for_the_message_it_met_and_pauses_the_queue()
    {
        // Review R4-X01: a failure before the server accepted the sender — here the sign-in — still holds the whole mail.
        database.Reset();
        await using var server = new FakeSmtpServer { AuthRefusal = "535 5.7.8 Authentication credentials invalid" };
        var options = Smtp(server.Port);
        options.UserName = "cabinet";
        options.Password = "wrong";
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, options, clock, Message("a@example.com"), Message("b@example.com"));
        using var sender = Sender(services, options, clock);

        Assert.Equal(2, await sender.SendDueAsync(Token));

        var held = await StoredAsync(services);
        var until = clock.GetUtcNow() + TimeSpan.FromMinutes(1);
        Assert.Equal((1, "AuthenticationException", until), (held[0].Attempts, held[0].LastError, held[0].NextAttemptAt));
        Assert.Equal((0, "AuthenticationException", until), (held[1].Attempts, held[1].LastError, held[1].NextAttemptAt));

        // A new message during the pause waits for it: no connection is opened.
        await QueueAsync(services, options, clock, Message("c@example.com"));
        var greetings = server.Commands.Count(static c => c.StartsWith("EHLO", StringComparison.Ordinal));
        Assert.Equal(0, await sender.SendDueAsync(Token));
        Assert.Equal(greetings, server.Commands.Count(static c => c.StartsWith("EHLO", StringComparison.Ordinal)));
        Assert.Empty(server.Delivered);
    }

    [Fact]
    public async Task A_recipient_refused_with_a_protocol_code_is_that_recipients_and_holds_no_other_mail()
    {
        // Review R4-X01: Postfix with reject_non_fqdn_recipient answers "504 5.5.2" to an address like ivan@ukrnet. Any
        // 5.5.x was the cabinet's side, so one such address paused all mail — activation and sign-in codes included —
        // for some sixteen hours of growing pauses. A refusal of RCPT TO is that recipient's: its message is dead, the
        // others go, and nothing is paused.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("ivan@ukrnet"), Message("a@example.com"), Message("b@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(3, await sender.SendDueAsync(Token));

        Assert.Equal(["a@example.com", "b@example.com"], server.Delivered);
        var dead = Assert.Single(await StoredAsync(services));
        Assert.Equal((1, "SmtpCommandException 504 5.5.2", (DateTimeOffset?)clock.GetUtcNow()), (dead.Attempts, dead.LastError, dead.FailedAt));

        // Nothing waits: a new message (an activation code) goes in the next round.
        await QueueAsync(services, Smtp(server.Port), clock, Message("code@example.com"));
        Assert.Equal(1, await sender.SendDueAsync(Token));
        Assert.Equal(["a@example.com", "b@example.com", "code@example.com"], server.Delivered);
    }

    [Fact]
    public async Task A_refusal_of_the_sender_after_the_session_delivered_mail_pauses_nothing()
    {
        // Review R4-X01: a session that delivered a message showed that the server works for the cabinet. A refusal of
        // MAIL FROM after it counts an attempt for the message it met, ends the session and gives the untried rest back
        // at once, with no attempt counted — no pause; the next session sends them.
        database.Reset();
        await using var server = new FakeSmtpServer { SenderRefusal = "503 5.5.1 Error: too many transactions", SenderRefusalAfter = 1 };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"), Message("b@example.com"), Message("c@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(3, await sender.SendDueAsync(Token));

        Assert.Equal(["a@example.com"], server.Delivered);
        var left = await StoredAsync(services);
        Assert.Equal((1, "SmtpCommandException 503 5.5.1", clock.GetUtcNow() + TimeSpan.FromMinutes(1), (DateTimeOffset?)null), (left[0].Attempts, left[0].LastError, left[0].NextAttemptAt, left[0].FailedAt));
        Assert.Equal((0, (string?)null, clock.GetUtcNow()), (left[1].Attempts, left[1].LastError, left[1].NextAttemptAt));

        // No pause: the next round opens a session at once and sends the untried one.
        Assert.Equal(1, await sender.SendDueAsync(Token));
        Assert.Equal(["a@example.com", "c@example.com"], server.Delivered);

        // The message that met the refusal goes after its own pause.
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(1, await sender.SendDueAsync(Token));
        Assert.Equal(["a@example.com", "c@example.com", "b@example.com"], server.Delivered);
        Assert.Empty(await StoredAsync(services));
    }

    [Fact]
    public async Task A_relay_that_refuses_outside_recipients_alike_drops_none_of_them_while_the_others_go()
    {
        // Review R4-V03: the class of a refusal is decided per session. A relay that refuses every outside recipient
        // (554 5.7.1) because of the cabinet's settings refused each of them "for good", and the queue was dropped,
        // activation codes included. The same refusal for two different recipients is the server refusing the cabinet:
        // the messages stay (an attempt counted: they were tried), the error is logged, the others of the session go.
        // A refusal about a mailbox (5.1.1) of two different domains is judged the same way.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("relay-a@mail.example"), Message("ok@example.com"), Message("relay-b@post.example"), Message("never-x@one.example"), Message("never-y@two.example"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(5, await sender.SendDueAsync(Token));

        Assert.Equal(["ok@example.com"], server.Delivered);
        var kept = await StoredAsync(services);
        Assert.Equal(4, kept.Count);
        Assert.All(kept, static r => Assert.Equal((1, (DateTimeOffset?)null), (r.Attempts, r.FailedAt)));
        Assert.Equal(["SmtpCommandException 554 5.7.1", "SmtpCommandException 554 5.7.1", "SmtpCommandException 550 5.1.1", "SmtpCommandException 550 5.1.1"], kept.Select(static r => r.LastError));
        Assert.All(kept, r => Assert.True(r.NextAttemptAt > clock.GetUtcNow()));
    }

    [Fact]
    public async Task A_single_refusal_for_good_amid_accepted_messages_is_the_recipients_and_kept_dead_for_the_operator()
    {
        // Review R4-V03: one refusal amid accepted messages stays a refusal of that recipient — and so do mistyped
        // addresses of one organization's domain (an import), refused alike as unknown mailboxes: they are told apart only
        // by the domain. Review R4-W02: a dead message is kept for the operator instead of being deleted.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("ok@org.example"), Message("never-a@org.example"), Message("never-b@org.example"), Message("ok2@org.example"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(4, await sender.SendDueAsync(Token));

        Assert.Equal(["ok@org.example", "ok2@org.example"], server.Delivered);
        var dead = await StoredAsync(services);
        Assert.Equal(2, dead.Count);
        Assert.All(dead, r => Assert.Equal((1, "SmtpCommandException 550 5.1.1", (DateTimeOffset?)clock.GetUtcNow()), (r.Attempts, r.LastError, r.FailedAt)));

        // Nothing sends a dead message.
        clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, await sender.SendDueAsync(Token));
    }

    [Fact]
    public async Task A_message_that_cannot_be_read_is_kept_dead_without_a_session()
    {
        // Review R4-W02: formerly deleted; the operator sees it among the dead (and may discard it).
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await using (var scope = services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.OutboxEmails.Add(new OutboxEmail([1, 2, 3], clock.GetUtcNow()));
            await master.SaveChangesAsync(Token);
        }

        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(1, await sender.SendDueAsync(Token));

        var dead = Assert.Single(await StoredAsync(services));
        Assert.Equal((1, (DateTimeOffset?)clock.GetUtcNow()), (dead.Attempts, dead.FailedAt));
        Assert.StartsWith("Unreadable: ", dead.LastError, StringComparison.Ordinal);
        Assert.Empty(server.Commands);
    }

    [Fact]
    public async Task A_dead_message_is_kept_thirty_days_then_cleared()
    {
        database.Reset();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Pickup(), clock, Message("a@example.com"), Message("b@example.com"));
        await KillAsync(services, clock, 0);
        using var sender = Sender(services, Pickup(), clock);

        clock.Advance(TimeSpan.FromDays(new EmailOptions().DeadRetentionDays) - TimeSpan.FromHours(2));
        await sender.ClearDeadAsync(Token);
        Assert.Equal(2, (await StoredAsync(services)).Count);

        clock.Advance(TimeSpan.FromHours(3));
        await sender.ClearDeadAsync(Token);
        Assert.Equal("b@example.com", services.GetRequiredService<EmailQueue>().Open(Assert.Single(await StoredAsync(services)).Payload).To);
    }

    [Fact]
    public async Task The_operator_lists_brings_back_and_discards_dead_e_mails_and_each_change_is_audited()
    {
        // Review R4-W02: the counterpart of "outbox retry" for the e-mail queue — a message dead after its ten attempts
        // or refused for good comes back once the cause is fixed; the operator sees the recipient's domain, never the
        // address or the content.
        database.Reset();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Pickup(), clock, Message("first@mail.example"), Message("second@post.example"), Message("waiting@example.com"));
        var rows = await StoredAsync(services);
        var (revived, discarded, waiting) = (rows[0].Id, rows[1].Id, rows[2].Id);
        await KillAsync(services, clock, 0, 1);
        var tool = new EmailAdministration(null!, clock);
        var queue = services.GetRequiredService<EmailQueue>();

        await using (var scope = services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var dead = await EmailAdministration.ListDeadAsync(master, queue, Token);

            Assert.Equal([revived, discarded], dead.Select(static d => d.Id));
            Assert.Equal(("mail.example", OutboxEmail.MaxAttempts, "SocketException"), (dead[0].RecipientDomain, dead[0].Attempts, dead[0].Error));
            Assert.Equal(("post.example", 1, "SmtpCommandException 550 5.1.1"), (dead[1].RecipientDomain, dead[1].Attempts, dead[1].Error));

            // Only a dead message is discarded or brought back: a waiting one and an unknown one are left alone.
            Assert.Null(await tool.DiscardAsync(master, queue, waiting, Token));
            Assert.Null(await tool.DiscardAsync(master, queue, Guid.NewGuid(), Token));
            Assert.Equal(discarded, (await tool.DiscardAsync(master, queue, discarded, Token))?.Id);
            Assert.Empty(await tool.RetryAsync(master, queue, waiting, Token));
            Assert.Equal([revived], (await tool.RetryAsync(master, queue, null, Token)).Select(static d => d.Id));
        }

        var left = await StoredAsync(services);
        Assert.Equal([revived, waiting], left.Select(static r => r.Id));
        Assert.Equal((0, (DateTimeOffset?)null, OutboxEmail.DueAtOnce), (left[0].Attempts, left[0].FailedAt, left[0].NextAttemptAt));
        await using (var scope = services.CreateAsyncScope())
        {
            var entries = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking().OrderBy(static e => e.Action).ToListAsync(Token);
            Assert.Equal([AuditActions.EmailDiscarded, AuditActions.EmailRetried], entries.Select(static e => e.Action));
            Assert.Equal([discarded.ToString(), revived.ToString()], entries.Select(static e => e.EntityId));
            Assert.All(entries, static e => Assert.Equal("email", e.UserName));
            Assert.Contains("post.example", entries[0].Details, StringComparison.Ordinal);
            Assert.Contains("mail.example", entries[1].Details, StringComparison.Ordinal);
            Assert.All(entries, static e => Assert.DoesNotContain("@", e.Details, StringComparison.Ordinal));
        }

        // The message brought back is sent by the next round.
        using var sender = Sender(services, Pickup(), clock);
        Assert.Equal(2, await sender.SendDueAsync(Token));
        Assert.Empty(await StoredAsync(services));
    }

    [Fact]
    public async Task A_stop_in_the_middle_of_a_batch_keeps_what_was_sent_and_gives_the_rest_back_at_once()
    {
        // Review R4-Q03: the outcome of each message is saved when the server answered it; the untried rest is due again
        // at once, no attempt counted (formerly the whole batch waited for its lease and the sent ones went again).
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("first@example.com"), Message("hang@example.com"), Message("third@example.com"));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        server.OnRecipient = recipient =>
        {
            if (recipient.StartsWith("hang", StringComparison.Ordinal))
            {
                stop.Cancel();
            }
        };
        using var sender = new SmtpEmailSender(services.GetRequiredService<EmailQueue>(), services.GetRequiredService<IServiceScopeFactory>(), Options.Create(Smtp(server.Port)), _folder.Environment, clock, NullLogger<SmtpEmailSender>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sender.SendDueAsync(stop.Token));

        Assert.Equal(["first@example.com"], server.Delivered);
        var left = await StoredAsync(services);
        Assert.Equal(2, left.Count);
        Assert.All(left, r => Assert.Equal((0, clock.GetUtcNow()), (r.Attempts, r.NextAttemptAt)));
    }

    [Fact]
    public async Task A_batch_stops_before_its_lease_runs_out_and_gives_the_rest_back()
    {
        // Review R4-Q03: another instance may claim the rows once the lease ran out, so the batch stops well before.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("first@example.com"), Message("second@example.com"), Message("third@example.com"));
        server.OnRecipient = recipient =>
        {
            if (recipient.StartsWith("first", StringComparison.Ordinal))
            {
                clock.Advance(TimeSpan.FromMinutes(11));
            }
        };
        using var sender = new SmtpEmailSender(services.GetRequiredService<EmailQueue>(), services.GetRequiredService<IServiceScopeFactory>(), Options.Create(Smtp(server.Port)), _folder.Environment, clock, NullLogger<SmtpEmailSender>.Instance);

        // The batch goes oldest first, though the statement that claims it returns its rows in no order.
        Assert.Equal(3, await sender.SendDueAsync(Token));

        Assert.Equal(["first@example.com"], server.Delivered);
        var left = await StoredAsync(services);
        Assert.Equal(2, left.Count);
        Assert.All(left, r => Assert.Equal((0, clock.GetUtcNow()), (r.Attempts, r.NextAttemptAt)));
    }

    [Fact]
    public void Every_attempt_of_a_message_carries_the_message_id_of_its_row()
    {
        // Review R4-Q04: a message sent again (the answer or the save after it was lost) is the same e-mail.
        var id = Guid.NewGuid();

        var first = SmtpEmailSender.ToMime(id, Message("a@example.com"), SmtpEmailSender.SenderOf(Smtp(25))!);
        var again = SmtpEmailSender.ToMime(id, Message("a@example.com"), SmtpEmailSender.SenderOf(Smtp(25))!);

        Assert.Equal($"{id:N}@example.com", first.MessageId);
        Assert.Equal(first.MessageId, again.MessageId);
        Assert.Equal($"{id:N}@localhost", SmtpEmailSender.ToMime(id, Message("a@example.com"), SmtpEmailSender.SenderOf(Pickup())!).MessageId);
    }

    [Fact]
    public async Task A_reaction_delivered_again_queues_its_e_mails_once_under_the_same_identifiers()
    {
        // Review R4-Q04: the e-mails of a reaction are named by its outbox message, so a second delivery adds nothing
        // still waiting (and would send one already sent with the same Message-ID).
        database.Reset();
        await using var services = Services();
        var origin = Guid.NewGuid();
        EmailMessage[] messages = [Message("a@example.com"), Message("b@example.com")];
        for (var delivery = 0; delivery < 2; delivery++)
        {
            // Review R4-V02: the second delivery lists the recipients in another order (the database promises none).
            await using var scope = services.CreateAsyncScope();
            await Outbox(scope, Pickup(), origin).SendAsync(delivery == 0 ? messages : [.. messages.Reverse()], Token);
        }

        var stored = await StoredAsync(services);
        Assert.Equal(new[] { EmailOutbox.KeyOf(origin, 0, messages[0]), EmailOutbox.KeyOf(origin, 0, messages[1]) }.Order(), stored.Select(static s => s.Id).Order());
        Assert.NotEqual(EmailOutbox.KeyOf(origin, 0, messages[0]), EmailOutbox.KeyOf(Guid.NewGuid(), 0, messages[0]));

        // Outside a reaction every call queues new e-mails.
        await using (var scope = services.CreateAsyncScope())
        {
            await Outbox(scope, Pickup()).SendAsync(messages, Token);
        }

        Assert.Equal(4, (await StoredAsync(services)).Count);
    }

    [Fact]
    public async Task Two_e_mails_of_one_reaction_to_one_person_with_one_subject_are_both_kept()
    {
        // Review R4-V02: told apart by their number among the alike ones, still the same in a second delivery.
        database.Reset();
        await using var services = Services();
        var origin = Guid.NewGuid();
        for (var delivery = 0; delivery < 2; delivery++)
        {
            await using var scope = services.CreateAsyncScope();
            await Outbox(scope, Pickup(), origin).SendAsync([Message("a@example.com"), Message("a@example.com") with { Text = "Інший" }], Token);
        }

        Assert.Equal(2, (await StoredAsync(services)).Count);
    }

    [Fact]
    public async Task A_server_that_closes_the_session_with_a_421_takes_no_attempt_from_the_next_message()
    {
        // Review R4-Y03: after "421 … closing" to a recipient the sender offered the next message to the closed
        // connection, which counted an attempt for it. The message that met the answer counts one; the others wait with it.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("closing@example.com"), Message("b@example.com"), Message("c@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(3, await sender.SendDueAsync(Token));

        var held = await StoredAsync(services);
        var until = clock.GetUtcNow() + TimeSpan.FromMinutes(1);
        Assert.Equal((1, "SmtpCommandException 421 4.3.2", until), (held[0].Attempts, held[0].LastError, held[0].NextAttemptAt));
        Assert.All(held.Skip(1), r => Assert.Equal((0, "SmtpCommandException 421 4.3.2", until), (r.Attempts, r.LastError, r.NextAttemptAt)));
        Assert.Empty(server.Delivered);
    }

    [Fact]
    public async Task A_421_after_a_delivery_counts_no_attempt_at_all_and_pauses_nothing()
    {
        // Review R4-Y03: a server that takes only so many messages per session ends it with a 421 to the next MAIL FROM.
        // That message did nothing: it goes in the next session with the rest, at once.
        database.Reset();
        await using var server = new FakeSmtpServer { SenderRefusal = "421 4.7.0 Too many messages in this session", SenderRefusalAfter = 1 };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"), Message("b@example.com"), Message("c@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(3, await sender.SendDueAsync(Token));

        Assert.Equal(["a@example.com"], server.Delivered);
        Assert.All(await StoredAsync(services), r => Assert.Equal((0, clock.GetUtcNow()), (r.Attempts, r.NextAttemptAt)));
        Assert.Equal(2, await sender.SendDueAsync(Token));
        Assert.Equal(1, await sender.SendDueAsync(Token));
        Assert.Equal(["a@example.com", "b@example.com", "c@example.com"], server.Delivered);
    }

    [Fact]
    public async Task A_connection_closed_after_a_refusal_for_good_takes_no_attempt_from_the_next_message()
    {
        // Review R4-Y03: whatever the answer was, the next message is not offered to a connection that is gone. Review
        // R4-A02: nothing of such a session shows that the refusal is the recipient's, so its message is not dead either.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("dropped@example.com"), Message("b@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(2, await sender.SendDueAsync(Token));

        var left = await StoredAsync(services);
        Assert.Equal((1, "SmtpCommandException 550 5.7.1", (DateTimeOffset?)null), (left[0].Attempts, left[0].LastError, left[0].FailedAt));
        Assert.Equal((0, (DateTimeOffset?)null, clock.GetUtcNow() + TimeSpan.FromMinutes(1)), (left[1].Attempts, left[1].FailedAt, left[1].NextAttemptAt));

        // Review R4-B03: the refused one is due with the other and goes after it. The server takes the other, so the
        // refusal, given again after a delivery, is this recipient's: the other waited for one pause and no longer.
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(2, await sender.SendDueAsync(Token));
        Assert.Equal(["b@example.com"], server.Delivered);
        var dead = Assert.Single(await StoredAsync(services));
        Assert.Equal((2, "SmtpCommandException 550 5.7.1", (DateTimeOffset?)clock.GetUtcNow()), (dead.Attempts, dead.LastError, dead.FailedAt));
        Assert.Equal(0, await sender.SendDueAsync(Token));
    }

    [Fact]
    public async Task A_server_that_refuses_for_good_and_hangs_up_kills_no_message_a_minute()
    {
        // Review R4-A02: a server that refuses the cabinet for good and closes the connection showed one refusal per
        // session, so it was taken for the recipient's own: the messages of the queue died one a minute.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("dropped@one.example"), Message("dropped@two.example"), Message("dropped@three.example"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        for (var minute = 0; minute < 10; minute++)
        {
            await sender.SendDueAsync(Token);
            clock.Advance(TimeSpan.FromMinutes(1));
        }

        var kept = await StoredAsync(services);
        Assert.Equal(3, kept.Count);
        Assert.All(kept, static r => Assert.Null(r.FailedAt));

        // Review R4-B03: each message meets the server once, then the first of them again after its growing pauses, and
        // the rest waits with the one refused: sessions at the minutes 0, 1, 2, 3 and 5 (formerly one every minute).
        Assert.Equal([3, 1, 1], kept.Select(static r => r.Attempts));
        Assert.Equal(5, server.Commands.Count(static c => c.StartsWith("EHLO", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task After_a_refusal_for_good_that_closed_the_session_the_rest_waits_for_the_refused_messages_next_attempt()
    {
        // Review R4-B03: the rest of the batch waited a fixed minute whatever the refused message's pause was, so a
        // server that refuses the cabinet altogether and hangs up got a session a minute. The rest waits for the next
        // attempt of the message refused, as after any other failure of a session that delivered nothing.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("dropped@one.example"), Message("dropped@two.example"), Message("dropped@three.example"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        // The first refusal: the first message counts an attempt, all wait a minute.
        Assert.Equal(3, await sender.SendDueAsync(Token));
        var rows = await StoredAsync(services);
        Assert.Equal([1, 0, 0], rows.Select(static r => r.Attempts));
        Assert.All(rows, r => Assert.Equal(clock.GetUtcNow() + TimeSpan.FromMinutes(1), r.NextAttemptAt));

        // The second and the third: the messages refused before go last, so another one meets the server each time —
        // refused alike.
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(3, await sender.SendDueAsync(Token));
        rows = await StoredAsync(services);
        Assert.Equal([1, 1, 0], rows.Select(static r => r.Attempts));
        Assert.All(rows, r => Assert.Equal(clock.GetUtcNow() + TimeSpan.FromMinutes(1), r.NextAttemptAt));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(3, await sender.SendDueAsync(Token));
        rows = await StoredAsync(services);
        Assert.Equal([1, 1, 1], rows.Select(static r => r.Attempts));
        Assert.All(rows, r => Assert.Equal(clock.GetUtcNow() + TimeSpan.FromMinutes(1), r.NextAttemptAt));

        // The fourth: the first message again, whose second pause is two minutes — and so is everybody's.
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(3, await sender.SendDueAsync(Token));
        rows = await StoredAsync(services);
        Assert.Equal([2, 1, 1], rows.Select(static r => r.Attempts));
        Assert.All(rows, r => Assert.Equal((clock.GetUtcNow() + TimeSpan.FromMinutes(2), (DateTimeOffset?)null), (r.NextAttemptAt, r.FailedAt)));

        // No session a minute later; one when the pause is over.
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(0, await sender.SendDueAsync(Token));
        Assert.Equal(4, server.Commands.Count(static c => c.StartsWith("EHLO", StringComparison.Ordinal)));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(3, await sender.SendDueAsync(Token));
        Assert.Equal(5, server.Commands.Count(static c => c.StartsWith("EHLO", StringComparison.Ordinal)));
        Assert.Empty(server.Delivered);
    }

    [Fact]
    public async Task A_sign_given_while_a_batch_is_claimed_ends_the_pause_its_session_begins()
    {
        // Review R4-B03: the operator's signs were read after the batch was claimed, so an "email resume" between the
        // two counted as known before the session, and the pause that session began slept through it.
        database.Reset();
        await using var server = new FakeSmtpServer { SenderRefusal = "550 5.1.0 Sender address rejected" };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
        var hook = new ClaimHook();
        await using var services = Services(interceptor: hook);
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);
        hook.BeforeClaim = () => ResumeAsync(services, clock.GetUtcNow());

        Assert.Equal(1, await sender.SendDueAsync(Token));
        Assert.Null(hook.BeforeClaim);
        Assert.Equal(1, Assert.Single(await StoredAsync(services)).Attempts);

        // The session failed and paused the queue; the operator's sign, given as its batch was claimed, ends that pause.
        server.SenderRefusal = null;
        await QueueAsync(services, Smtp(server.Port), clock, Message("b@example.com"));
        Assert.Equal(1, await sender.SendDueAsync(Token));
        Assert.Equal(["b@example.com"], server.Delivered);
    }

    [Fact]
    public async Task A_server_that_answers_the_probe_with_an_error_and_keeps_the_session_delays_nothing()
    {
        // Review R4-B03: after a failure of one message the session is asked whether it stands (NOOP). A server that
        // answers the command with an error — one that does not know it — answered all the same: the connection is
        // fine, and the rest of the batch waited a minute for nothing.
        database.Reset();
        await using var server = new FakeSmtpServer { ProbeAnswer = "502 5.5.1 Command not implemented" };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("bad@example.com") with { Subject = null! }, Message("a@example.com"), Message("b@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(3, await sender.SendDueAsync(Token));

        Assert.Equal(["a@example.com", "b@example.com"], server.Delivered);
        Assert.Single(server.Commands, static c => c.StartsWith("EHLO", StringComparison.Ordinal));
        Assert.Single(server.Commands, static c => c == "NOOP");
        var kept = Assert.Single(await StoredAsync(services));
        Assert.Equal((1, "ArgumentNullException", (DateTimeOffset?)null), (kept.Attempts, kept.LastError, kept.FailedAt));
    }

    [Fact]
    public async Task A_server_that_ends_the_session_at_the_probe_still_puts_the_rest_off()
    {
        // A 421 is the server closing the session (RFC 5321 §3.8): no answer that the session stands.
        database.Reset();
        await using var server = new FakeSmtpServer { ProbeAnswer = "421 4.3.2 Service shutting down" };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("bad@example.com") with { Subject = null! }, Message("a@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(2, await sender.SendDueAsync(Token));

        Assert.Empty(server.Delivered);
        var rows = await StoredAsync(services);
        Assert.Equal([1, 0], rows.Select(static r => r.Attempts));
        Assert.Equal(clock.GetUtcNow() + TimeSpan.FromMinutes(1), rows[1].NextAttemptAt);
    }

    [Fact]
    public async Task A_refusal_for_good_that_closes_a_session_which_delivered_mail_is_the_recipients()
    {
        // Review R4-A02: the session took a message before, so the server works for the cabinet; the refusal is this
        // recipient's, the connection closed or not.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"), Message("dropped@example.com"), Message("b@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(3, await sender.SendDueAsync(Token));
        Assert.Equal(1, await sender.SendDueAsync(Token));

        Assert.Equal(["a@example.com", "b@example.com"], server.Delivered);
        var dead = Assert.Single(await StoredAsync(services));
        Assert.Equal((1, (DateTimeOffset?)clock.GetUtcNow()), (dead.Attempts, dead.FailedAt));
    }

    [Fact]
    public async Task Failures_of_single_messages_share_one_session()
    {
        // Review R4-Z04: a failure that leaves the session standing (here a message MimeKit cannot build) ended it, so
        // every such message of the batch cost a connection, a greeting and a sign-in of its own.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(
            services,
            Smtp(server.Port),
            clock,
            Message("bad1@example.com") with { Subject = null! },
            Message("bad2@example.com") with { Subject = null! },
            Message("a@example.com"),
            Message("bad3@example.com") with { Subject = null! },
            Message("b@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(5, await sender.SendDueAsync(Token));

        Assert.Equal(["a@example.com", "b@example.com"], server.Delivered);
        Assert.Single(server.Commands, static c => c.StartsWith("EHLO", StringComparison.Ordinal));
        Assert.Equal(3, server.Commands.Count(static c => c == "NOOP"));
        var kept = await StoredAsync(services);
        Assert.Equal(3, kept.Count);
        Assert.All(kept, r => Assert.Equal((1, "ArgumentNullException", (DateTimeOffset?)null), (r.Attempts, r.LastError, r.FailedAt)));
        Assert.Equal(0, await sender.SendDueAsync(Token));
    }

    [Fact]
    public async Task A_round_claims_no_more_than_a_batch_whatever_the_plan()
    {
        // Review R4-A03: "WHERE id IN (SELECT … LIMIT 50 FOR UPDATE SKIP LOCKED)" planned as a nested loop reads the
        // subquery again for every row, and each reading skips the rows already claimed, so one round took them all. The
        // connection here leaves PostgreSQL hardly another plan for such a statement.
        database.Reset();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services(" -c enable_hashjoin=off -c enable_mergejoin=off -c enable_hashagg=off -c enable_sort=off -c enable_material=off -c enable_indexscan=off -c enable_indexonlyscan=off -c enable_bitmapscan=off");
        await QueueAsync(services, Pickup(), clock, [.. Enumerable.Range(0, (SmtpEmailSender.BatchSize * 2) + 10).Select(static i => Message($"p{i}@example.com"))]);
        using var sender = Sender(services, Pickup(), clock);

        Assert.Equal(SmtpEmailSender.BatchSize, await sender.SendDueAsync(Token));
        Assert.Equal(SmtpEmailSender.BatchSize + 10, (await StoredAsync(services)).Count);
        Assert.Equal(SmtpEmailSender.BatchSize, await sender.SendDueAsync(Token));
        Assert.Equal(10, await sender.SendDueAsync(Token));
        Assert.Empty(await StoredAsync(services));
    }

    [Fact]
    public async Task A_code_goes_before_a_flood_of_notices_which_still_moves()
    {
        // Audit RATE-10: two hundred notices about requests kept an activation code waiting past its ten minutes.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, [.. Enumerable.Range(0, 200).Select(static i => Message($"notice{i}@example.com"))]);
        await QueueAsync(
            services,
            Smtp(server.Port),
            clock,
            Message("invitation@example.com") with { Priority = EmailPriority.Invitation },
            Message("code@example.com") with { Priority = EmailPriority.Security });
        using var sender = Sender(services, Smtp(server.Port), clock);

        Assert.Equal(SmtpEmailSender.BatchSize, await sender.SendDueAsync(Token));

        Assert.Equal(["code@example.com", "invitation@example.com", "notice0@example.com"], server.Delivered.Take(3));

        // While codes keep coming, the oldest notices still get their part of every batch.
        await QueueAsync(services, Smtp(server.Port), clock, [.. Enumerable.Range(0, SmtpEmailSender.BatchSize).Select(static i => Message($"code{i}@example.com") with { Priority = EmailPriority.Security })]);
        var before = server.Delivered.Count(static to => to.StartsWith("notice", StringComparison.Ordinal));
        Assert.Equal(SmtpEmailSender.BatchSize, await sender.SendDueAsync(Token));
        Assert.Equal(before + SmtpEmailSender.OldestInBatch, server.Delivered.Count(static to => to.StartsWith("notice", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_code_queued_in_the_middle_of_a_batch_does_not_wait_for_the_rest_of_it()
    {
        // Review R4-C06: a batch is claimed whole, so a sign-in code queued while it was being sent waited for every
        // message of it. The batch is cut short for it: the rest is given back, no attempt counted, and follows the code.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var options = Smtp(server.Port);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, options, clock, [.. Enumerable.Range(0, 20).Select(static i => Message($"notice{i}@example.com"))]);
        using var sender = Sender(services, options, clock);
        server.WhenRecipientAsync = async recipient =>
        {
            if (recipient == "notice2@example.com")
            {
                // Queued while the third notice is being sent (the clock moves a second with it).
                await QueueAsync(services, options, clock, Message("code@example.com") with { Priority = EmailPriority.Security });
            }
        };

        Assert.Equal(20, await sender.SendDueAsync(Token));

        Assert.Equal(["notice0@example.com", "notice1@example.com", "notice2@example.com"], server.Delivered);
        var left = await StoredAsync(services);
        Assert.Equal(18, left.Count);
        Assert.All(left, r => Assert.Equal((0, (string?)null, (DateTimeOffset?)null, true), (r.Attempts, r.LastError, r.FailedAt, r.NextAttemptAt <= clock.GetUtcNow())));

        Assert.Equal(18, await sender.SendDueAsync(Token));
        Assert.Equal("code@example.com", server.Delivered[3]);
        Assert.Equal(21, server.Delivered.Count);
        Assert.Empty(await StoredAsync(services));
    }

    [Fact]
    public async Task A_batch_cut_short_does_not_drop_a_message_on_one_refusal_nobody_else_met_yet()
    {
        // Review R4-E04: the cut ended the session after its first refusal, which then looked like the recipient's.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var options = Smtp(server.Port);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, options, clock, Message("relay-a@mail.example"), Message("relay-b@post.example"));
        using var sender = Sender(services, options, clock);
        server.WhenRecipientAsync = async recipient =>
        {
            if (recipient == "relay-a@mail.example")
            {
                // Queued while the first message is refused (the clock moves a second with it).
                await QueueAsync(services, options, clock, Message("relay-code@code.example") with { Priority = EmailPriority.Security });
            }
        };

        Assert.Equal(2, await sender.SendDueAsync(Token));

        var kept = await StoredAsync(services);
        Assert.Equal(3, kept.Count);
        Assert.All(kept, static r => Assert.Null(r.FailedAt));
    }

    [Fact]
    public async Task Of_two_batches_cut_short_in_a_row_the_second_first_sends_the_oldest_of_its_rest()
    {
        // Review R4-C06 with audit RATE-10: while codes keep coming, every batch would be cut after its codes and the
        // notices would never move. The second cut in a row gives back only what is left after the oldest of the rest.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var options = Smtp(server.Port);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, options, clock, [.. Enumerable.Range(0, 20).Select(static i => Message($"notice{i}@example.com"))]);
        using var sender = Sender(services, options, clock);
        server.WhenRecipientAsync = async recipient =>
        {
            var next = recipient switch
            {
                "notice1@example.com" => "code-a@example.com",
                "code-a@example.com" => "code-b@example.com",
                _ => null,
            };
            if (next is not null)
            {
                await QueueAsync(services, options, clock, Message(next) with { Priority = EmailPriority.Security });
            }
        };

        // The first cut gives everything back.
        Assert.Equal(20, await sender.SendDueAsync(Token));
        Assert.Equal(["notice0@example.com", "notice1@example.com"], server.Delivered);

        // The second code comes while the first is sent: the batch still sends the oldest of the notices.
        Assert.Equal(19, await sender.SendDueAsync(Token));
        Assert.Equal(["code-a@example.com", .. Enumerable.Range(2, SmtpEmailSender.OldestInBatch).Select(static i => $"notice{i}@example.com")], server.Delivered.Skip(2));

        Assert.Equal(9, await sender.SendDueAsync(Token));
        Assert.Equal("code-b@example.com", server.Delivered[3 + SmtpEmailSender.OldestInBatch]);
        Assert.Equal(22, server.Delivered.Count);
        Assert.Empty(await StoredAsync(services));
    }

    [Fact]
    public async Task A_batch_is_not_cut_short_for_what_its_claim_had_no_room_for()
    {
        // Audit RATE-10 kept under review R4-C06: the invitations the urgent part of the batch had no room for are more
        // urgent than its oldest part, the notices — which are their share of the batch, so they go.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var options = Smtp(server.Port);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, options, clock, [.. Enumerable.Range(0, SmtpEmailSender.OldestInBatch).Select(static i => Message($"notice{i}@example.com"))]);
        await QueueAsync(services, options, clock, [.. Enumerable.Range(0, SmtpEmailSender.BatchSize).Select(static i => Message($"invitation{i}@example.com") with { Priority = EmailPriority.Invitation })]);
        using var sender = Sender(services, options, clock);
        server.OnRecipient = recipient =>
        {
            if (recipient == "notice0@example.com")
            {
                // Time passes, so the batch looks for a more urgent message before the next notice.
                clock.Advance(TimeSpan.FromSeconds(2));
            }
        };

        Assert.Equal(SmtpEmailSender.BatchSize, await sender.SendDueAsync(Token));

        Assert.Equal(SmtpEmailSender.OldestInBatch, server.Delivered.Count(static to => to.StartsWith("notice", StringComparison.Ordinal)));
        var left = await StoredAsync(services);
        Assert.Equal(SmtpEmailSender.OldestInBatch, left.Count);
        Assert.All(left, static r => Assert.Equal((int)EmailPriority.Invitation, r.Priority));
    }

    [Fact]
    public async Task Only_the_operator_ends_a_pause_not_a_message_that_comes_due()
    {
        // Review R4-A01: a message another server put off without an attempt looks, once its time has come, like one the
        // operator brought back; every such row ended the pause and opened a session to a server known to refuse.
        database.Reset();
        await using var server = new FakeSmtpServer { SenderRefusal = "550 5.1.0 Sender address rejected" };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);
        Assert.Equal(1, await sender.SendDueAsync(Token));

        await QueueAsync(services, Smtp(server.Port), clock, Message("other@example.com"));
        await using var scope = services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        (await master.OutboxEmails.OrderBy(static e => e.CreatedAt).LastAsync(Token)).Postpone(clock.GetUtcNow(), "SocketException");
        await master.SaveChangesAsync(Token);

        Assert.Equal(0, await sender.SendDueAsync(Token));

        // Nor does another operator's action on the queue.
        master.Add(new AuditEntry(clock.GetUtcNow(), AuditActions.EmailDiscarded, null, "email", nameof(OutboxEmail), null, "x", null));
        await master.SaveChangesAsync(Token);
        Assert.Equal(0, await sender.SendDueAsync(Token));

        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(2, await sender.SendDueAsync(Token));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-3)]
    public async Task The_operators_sign_reaches_every_paused_server_whatever_the_clocks_say(int hours)
    {
        // Reviews R4-A01, R4-A02: the command runs on a machine whose clock is hours ahead or behind. Two servers pause;
        // both open a session at the next round, though the first one takes every row — and only once for one command.
        database.Reset();
        await using var server = new FakeSmtpServer { SenderRefusal = "550 5.1.0 Sender address rejected" };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"));
        using var first = Sender(services, Smtp(server.Port), clock);
        using var second = Sender(services, Smtp(server.Port), clock);
        Assert.Equal(1, await first.SendDueAsync(Token));
        await QueueAsync(services, Smtp(server.Port), clock, Message("b@example.com"));
        Assert.Equal(1, await second.SendDueAsync(Token));
        Assert.Equal((0, 0), (await first.SendDueAsync(Token), await second.SendDueAsync(Token)));

        await ResumeAsync(services, clock.GetUtcNow().AddHours(hours));
        Assert.Equal(2, await first.SendDueAsync(Token));
        await QueueAsync(services, Smtp(server.Port), clock, Message("c@example.com"));
        Assert.Equal(1, await second.SendDueAsync(Token));

        // Still refused: each pauses again, and the command already answered ends nothing.
        Assert.Equal((0, 0), (await first.SendDueAsync(Token), await second.SendDueAsync(Token)));

        // With nothing but new messages waiting the command still ends the pauses.
        server.SenderRefusal = null;
        await ResumeAsync(services, clock.GetUtcNow().AddHours(hours));
        Assert.Equal(3, await second.SendDueAsync(Token));
        await QueueAsync(services, Smtp(server.Port), clock, Message("d@example.com"));
        Assert.Equal(0, await ResumeAsync(services, clock.GetUtcNow().AddHours(hours)));
        Assert.Equal(1, await first.SendDueAsync(Token));
        Assert.Equal(["a@example.com", "b@example.com", "c@example.com", "d@example.com"], server.Delivered);
    }

    [Fact]
    public async Task The_operator_resumes_the_waiting_e_mails_and_a_running_sender_notices()
    {
        // Review R4-X05 (= R4-W02): once the mail server had refused the cabinet for long, the repaired queue waited up to
        // eight hours, and a running sender kept its own pause whatever the operator did. The command makes the waiting
        // e-mails due again in the database, and every sender asks it: here two of them, as two servers would be.
        database.Reset();
        await using var server = new FakeSmtpServer { SenderRefusal = "550 5.1.0 Sender address rejected" };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("a@example.com"), Message("b@example.com"));
        using var sender = Sender(services, Smtp(server.Port), clock);
        for (var round = 0; round < 6; round++)
        {
            Assert.Equal(2, await sender.SendDueAsync(Token));
            clock.Advance((await StoredAsync(services))[0].NextAttemptAt - clock.GetUtcNow());
        }

        Assert.Equal(2, await sender.SendDueAsync(Token));
        var planned = (await StoredAsync(services))[0].NextAttemptAt;
        Assert.Equal(clock.GetUtcNow() + TimeSpan.FromHours(2), planned);
        server.SenderRefusal = null;
        Assert.Equal(0, await sender.SendDueAsync(Token));

        var tool = new EmailAdministration(null!, clock);
        await using (var scope = services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            Assert.Equal(new WaitingEmails(2, planned), await EmailAdministration.GetWaitingAsync(master, Token));
            Assert.Equal(2, await tool.ResumeAsync(master, services.GetRequiredService<EmailQueue>(), Token));
            Assert.Equal(new WaitingEmails(0, null), await EmailAdministration.GetWaitingAsync(master, Token));
            Assert.Equal(0, await tool.ResumeAsync(master, services.GetRequiredService<EmailQueue>(), Token));

            // Every use of the command is audited: it ends the servers' pauses even when no e-mail waits (review R4-A01).
            var entries = await master.AuditEntries.AsNoTracking().ToListAsync(Token);
            Assert.Equal(2, entries.Count);
            Assert.All(entries, static e => Assert.Equal((AuditActions.EmailResumed, "email"), (e.Action, e.UserName)));
            Assert.Single(entries, static e => e.Details!.StartsWith("2 waiting e-mail(s)", StringComparison.Ordinal));
            Assert.All(entries, static e => Assert.DoesNotContain("@", e.Details, StringComparison.Ordinal));
        }

        Assert.All(await StoredAsync(services), static r => Assert.Equal((0, OutboxEmail.DueAtOnce), (r.Attempts, r.NextAttemptAt)));
        Assert.Equal(2, await sender.SendDueAsync(Token));
        Assert.Equal(["a@example.com", "b@example.com"], server.Delivered);
    }

    [Fact]
    public async Task Resuming_leaves_a_message_another_server_is_sending_whatever_the_clocks_say()
    {
        // Review R4-X05: a claimed message is due again only when its lease ends and has no error; making it due would
        // send it twice. Review R4-A02: the lease of a server whose clock is hours ahead is no other sign.
        database.Reset();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Pickup(), clock, Message("leased@example.com"), Message("waiting@example.com"));
        var rows = await StoredAsync(services);
        var (leased, waiting) = (rows[0].Id, rows[1].Id);
        var lease = clock.GetUtcNow().AddHours(4) + SmtpEmailSender.Lease;
        await using var scope = services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        await master.OutboxEmails.Where(e => e.Id == leased).ExecuteUpdateAsync(set => set.SetProperty(static e => e.NextAttemptAt, lease), Token);
        await master.OutboxEmails.Where(e => e.Id == waiting).ExecuteUpdateAsync(set => set.SetProperty(static e => e.NextAttemptAt, lease).SetProperty(static e => e.LastError, "SocketException"), Token);

        Assert.Equal(1, await new EmailAdministration(null!, clock).ResumeAsync(master, services.GetRequiredService<EmailQueue>(), Token));

        rows = await StoredAsync(services);
        Assert.Equal([lease, OutboxEmail.DueAtOnce], rows.Select(static r => r.NextAttemptAt));
    }

    [Fact]
    public async Task A_dead_e_mail_brought_back_is_tried_at_the_next_round_even_during_a_pause()
    {
        // Review R4-X05: "email retry" promised a sending within a quarter of a minute, while a running sender slept
        // through its pause after a failure of the session — up to eight hours.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, Smtp(server.Port), clock, Message("dead@example.com"), Message("a@example.com"));
        await KillAsync(services, clock, 0);
        server.SenderRefusal = "451 4.3.2 System not accepting network messages";
        using var sender = Sender(services, Smtp(server.Port), clock);
        Assert.Equal(1, await sender.SendDueAsync(Token));
        server.SenderRefusal = null;
        Assert.Equal(0, await sender.SendDueAsync(Token));

        await using (var scope = services.CreateAsyncScope())
        {
            Assert.Single(await new EmailAdministration(null!, clock).RetryAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), services.GetRequiredService<EmailQueue>(), null, Token));
        }

        Assert.Equal(1, await sender.SendDueAsync(Token));
        Assert.Equal(["dead@example.com"], server.Delivered);
        Assert.Equal((1, (DateTimeOffset?)null), (Assert.Single(await StoredAsync(services)).Attempts, (await StoredAsync(services))[0].FailedAt));
    }

    [Theory]
    [InlineData("КОД <no-reply@example.com>")]
    [InlineData("КОД")]
    [InlineData("кабінет@example.com")]
    public async Task A_sender_address_that_is_none_kills_no_message(string from)
    {
        // Review R4-X06: the sender's address was parsed with each message, so a name in Email:FromAddress looked like a
        // recipient's address that cannot be written, and every e-mail of the queue died at once.
        database.Reset();
        await using var server = new FakeSmtpServer();
        var options = Smtp(server.Port);
        options.FromAddress = from;
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        await QueueAsync(services, options, clock, Message("a@example.com"), Message("b@example.com"));
        using var sender = Sender(services, options, clock);

        Assert.Equal(2, await sender.SendDueAsync(Token));

        var until = clock.GetUtcNow() + TimeSpan.FromMinutes(1);
        Assert.All(await StoredAsync(services), r => Assert.Equal((0, "Email:FromAddress", until, (DateTimeOffset?)null), (r.Attempts, r.LastError, r.NextAttemptAt, r.FailedAt)));
        Assert.Equal(0, await sender.SendDueAsync(Token));
        Assert.Empty(server.Commands);
    }

    [Fact]
    public void The_sender_is_the_plain_address_with_the_name_of_its_own_setting()
    {
        var options = Smtp(25);
        options.FromAddress = " No-Reply@пошта.укр ";
        options.FromName = "Кабінет";

        var sender = SmtpEmailSender.SenderOf(options);

        Assert.Equal(("No-Reply@xn--80a1acn3a.xn--j1amh", "Кабінет"), (sender?.Address, sender?.Name));
    }

    /// <summary>
    /// Makes queued messages dead, by their place among the stored ones (oldest first): the first one named after its
    /// ten failed attempts, the others refused for good.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="places">The places of the messages.</param>
    /// <returns>A task.</returns>
    private static async Task KillAsync(ServiceProvider services, FakeTimeProvider clock, params int[] places)
    {
        await using var scope = services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var rows = await master.OutboxEmails.OrderBy(static e => e.CreatedAt).ThenBy(static e => e.Id).ToListAsync(Token);
        for (var index = 0; index < places.Length; index++)
        {
            var row = rows[places[index]];
            if (index == 0)
            {
                for (var attempt = 0; attempt < OutboxEmail.MaxAttempts; attempt++)
                {
                    row.Failed(clock.GetUtcNow(), "SocketException");
                }
            }
            else
            {
                row.Refused(clock.GetUtcNow(), "SmtpCommandException 550 5.1.1");
            }
        }

        await master.SaveChangesAsync(Token);
    }

    /// <summary>
    /// Runs the operator's <c>email resume</c> on a machine with a clock of its own.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="now">What that clock says.</param>
    /// <returns>The messages made due.</returns>
    private static async Task<int> ResumeAsync(ServiceProvider services, DateTimeOffset now)
    {
        await using var scope = services.CreateAsyncScope();
        return await new EmailAdministration(null!, new FakeTimeProvider(now)).ResumeAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), services.GetRequiredService<EmailQueue>(), Token);
    }

    /// <summary>
    /// A plain message.
    /// </summary>
    /// <param name="to">The recipient.</param>
    /// <returns>The message.</returns>
    private static EmailMessage Message(string to) => new(to, "Отримувач", "Тема", "<p>Текст</p>", "Текст");

    /// <summary>
    /// The outbox of a scope with the given settings.
    /// </summary>
    /// <param name="scope">The scope (its master database).</param>
    /// <param name="options">The settings.</param>
    /// <param name="origin">The outbox message whose reaction sends the e-mails, if any.</param>
    /// <param name="clock">The clock (the system's by default).</param>
    /// <returns>The outbox.</returns>
    private static EmailOutbox Outbox(AsyncServiceScope scope, EmailOptions options, Guid? origin = null, TimeProvider? clock = null) => new(
        Options.Create(options),
        scope.ServiceProvider.GetRequiredService<EmailQueue>(),
        scope.ServiceProvider.GetRequiredService<EmailWakeInterceptor>(),
        scope.ServiceProvider.GetRequiredService<MasterDbContext>(),
        scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
        new DeliveredMessage { Id = origin },
        clock ?? TimeProvider.System,
        NullLogger<EmailOutbox>.Instance);

    /// <summary>
    /// Queues messages one after another, a second apart on a clock, so the sender takes them in this order.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="options">The settings.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="messages">The messages.</param>
    /// <returns>A task.</returns>
    private static async Task QueueAsync(ServiceProvider services, EmailOptions options, FakeTimeProvider clock, params EmailMessage[] messages)
    {
        foreach (var message in messages)
        {
            await using var scope = services.CreateAsyncScope();
            await Outbox(scope, options, clock: clock).SendAsync([message], Token);
            clock.Advance(TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>
    /// Settings that write e-mails into the folder <c>mail</c> of the content root.
    /// </summary>
    /// <returns>The settings.</returns>
    private static EmailOptions Pickup() => new() { PickupDirectory = "mail" };

    /// <summary>
    /// Settings that send through a plain SMTP server on this machine.
    /// </summary>
    /// <param name="port">The server's port.</param>
    /// <returns>The settings.</returns>
    private static EmailOptions Smtp(int port) => new() { Host = "127.0.0.1", Port = port, Security = EmailSecurity.None, FromAddress = "cabinet@example.com" };

    /// <summary>
    /// A port of this machine nothing listens on.
    /// </summary>
    /// <returns>The port.</returns>
    private static int ClosedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// The rows of the e-mail outbox, oldest first.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The rows.</returns>
    private static async Task<List<OutboxEmail>> StoredAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().OutboxEmails.AsNoTracking().OrderBy(static e => e.CreatedAt).ThenBy(static e => e.Id).ToListAsync(Token);
    }

    /// <summary>
    /// Whether the sender was woken (takes the wake).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>True when woken.</returns>
    private static Task<bool> Woken(ServiceProvider services) => services.GetRequiredService<EmailQueue>().WaitAsync(TimeSpan.Zero, Token);

    /// <summary>
    /// Whether no row is still held by the sender's lease of its batch (15 minutes): the message the session met saves
    /// its attempt as soon as the server answered, and the untried ones are put off a moment later, so a test that reads
    /// in between would see the lease (a race of the test, not of the sender).
    /// </summary>
    /// <param name="rows">The stored messages.</param>
    /// <returns>Whether every row is due within ten minutes of its creation.</returns>
    private static bool NoneLeased(List<OutboxEmail> rows) => rows.All(static r => r.NextAttemptAt < r.CreatedAt.AddMinutes(10));

    /// <summary>
    /// A sender on the services with the given settings and clock.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="options">The settings.</param>
    /// <param name="clock">The clock.</param>
    /// <returns>The sender (not started).</returns>
    private SmtpEmailSender Sender(ServiceProvider services, EmailOptions options, TimeProvider clock)
        => new(services.GetRequiredService<EmailQueue>(), services.GetRequiredService<IServiceScopeFactory>(), Options.Create(options), _folder.Environment, clock, NullLogger<SmtpEmailSender>.Instance);

    /// <summary>
    /// The services of the outbox and the sender on the master test database.
    /// </summary>
    /// <param name="settings">Settings of PostgreSQL for the connections (<c>-c name=value</c>), if any.</param>
    /// <param name="interceptor">An interceptor of every context (<see cref="ClaimHook"/>), if any.</param>
    /// <returns>The services.</returns>
    private ServiceProvider Services(string? settings = null, IInterceptor? interceptor = null) => new ServiceCollection()
        .AddDbContext<MasterDbContext>((provider, o) =>
        {
            database.UseMaster(o);
            o.AddInterceptors(provider.GetRequiredService<EmailWakeInterceptor>());
            if (interceptor is not null)
            {
                o.AddInterceptors(interceptor);
            }

            if (settings is not null)
            {
                var connection = new NpgsqlConnectionStringBuilder(RelationalOptionsExtension.Extract(o.Options).ConnectionString);
                connection.Options += settings;
                o.UseNpgsql(connection.ConnectionString);
            }
        })
        .AddSingleton(new EmailQueue(new EphemeralDataProtectionProvider()))
        .AddScoped<EmailWakeInterceptor>()
        .BuildServiceProvider();

    /// <summary>
    /// Stores messages through the outbox and runs the sender until it reports them written (a file that merely exists
    /// may still be being written).
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <param name="messages">The messages.</param>
    /// <returns>The written files.</returns>
    private async Task<string[]> SendAsync(EmailOptions options, params EmailMessage[] messages)
    {
        database.Reset();
        var log = new SentLog();
        await using var services = Services();
        await using (var scope = services.CreateAsyncScope())
        {
            await Outbox(scope, options).SendAsync(messages, Token);
        }

        using var sender = new SmtpEmailSender(services.GetRequiredService<EmailQueue>(), services.GetRequiredService<IServiceScopeFactory>(), Options.Create(options), _folder.Environment, TimeProvider.System, log);
        await sender.StartAsync(Token);
        await Eventually.UntilAsync(() => log.Sent >= messages.Length, TimeSpan.FromSeconds(10), $"{messages.Length} e-mails sent");

        await sender.StopAsync(Token);
        var folder = Path.Combine(_folder.Path, "mail");
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.eml") : [];
        Assert.Equal(messages.Length, files.Length);
        return files;
    }

    /// <summary>
    /// Stores messages through the outbox and runs the sender until the rows of the table satisfy a condition.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <param name="done">The condition on the rows of the table.</param>
    /// <param name="what">What is awaited.</param>
    /// <param name="messages">The messages.</param>
    /// <returns>The rows left in the table.</returns>
    private async Task<List<OutboxEmail>> RunUntilAsync(EmailOptions options, Func<List<OutboxEmail>, bool> done, string what, params EmailMessage[] messages)
    {
        database.Reset();
        await using var services = Services();
        await using (var scope = services.CreateAsyncScope())
        {
            await Outbox(scope, options).SendAsync(messages, Token);
        }

        using var sender = new SmtpEmailSender(services.GetRequiredService<EmailQueue>(), services.GetRequiredService<IServiceScopeFactory>(), Options.Create(options), _folder.Environment, TimeProvider.System, NullLogger<SmtpEmailSender>.Instance);
        await sender.StartAsync(Token);
        var rows = await Eventually.GetAsync(
            async () =>
            {
                var queued = await StoredAsync(services);
                return done(queued) ? queued : null;
            },
            TimeSpan.FromSeconds(15),
            what);
        await sender.StopAsync(Token);
        return rows;
    }

    /// <summary>
    /// A plain SMTP server on this machine that answers by the recipient: an address starting with <c>later</c> is
    /// refused for now (450), one starting with <c>never</c> for good (550 5.1.1), one starting with <c>full</c> by a full
    /// mailbox (552 5.2.2, for now), one starting with <c>relay</c> as a relay refuses outside recipients (554 5.7.1), one
    /// whose domain has no dot as Postfix's <c>reject_non_fqdn_recipient</c> does (504 5.5.2), <c>closing@…</c> by a server
    /// going down (421, and the connection closed), <c>dropped@…</c> for good with the connection closed (550 5.7.1), the
    /// others are accepted; a <see cref="SenderRefusal"/> of 421 closes the connection too;
    /// with <see cref="SenderRefusal"/> it refuses the sender of every message (once a connection delivered
    /// <see cref="SenderRefusalAfter"/>). It accepts any sign-in unless <see cref="AuthRefusal"/> says otherwise, answers
    /// a <c>NOOP</c> with <see cref="ProbeAnswer"/> (a 421 closes the connection) and
    /// remembers the commands and the recipients of the delivered messages.
    /// </summary>
    private sealed class FakeSmtpServer : IAsyncDisposable
    {
        /// <summary>
        /// The listening socket.
        /// </summary>
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        /// <summary>
        /// Stops the server.
        /// </summary>
        private readonly CancellationTokenSource _stop = new();

        /// <summary>
        /// The commands received.
        /// </summary>
        private readonly ConcurrentQueue<string> _commands = new();

        /// <summary>
        /// The recipients of the delivered messages.
        /// </summary>
        private readonly ConcurrentQueue<string> _delivered = new();

        /// <summary>
        /// The loop accepting connections.
        /// </summary>
        private readonly Task _serving;

        /// <summary>
        /// Initializes a new instance of the <see cref="FakeSmtpServer"/> class and starts listening.
        /// </summary>
        public FakeSmtpServer()
        {
            _listener.Start();
            _serving = ServeAsync();
        }

        /// <summary>
        /// Gets the port.
        /// </summary>
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        /// <summary>
        /// Gets the commands received so far.
        /// </summary>
        public IReadOnlyList<string> Commands => [.. _commands];

        /// <summary>
        /// Gets the recipients of the messages delivered so far.
        /// </summary>
        public IReadOnlyList<string> Delivered => [.. _delivered];

        /// <summary>
        /// Gets or sets what runs when a recipient is named (before the answer; <c>hang@…</c> is never answered).
        /// </summary>
        public Action<string>? OnRecipient { get; set; }

        /// <summary>
        /// Gets or sets what the server awaits when a recipient is named, before <see cref="OnRecipient"/> and the answer
        /// (a message queued while another one is being sent).
        /// </summary>
        public Func<string, Task>? WhenRecipientAsync { get; set; }

        /// <summary>
        /// Gets or sets the answer to <c>NOOP</c>, by which the sender asks whether the session stands (<c>502 5.5.1
        /// Command not implemented</c>; a 421 closes the connection); <see langword="null"/>: 250.
        /// </summary>
        public string? ProbeAnswer { get; set; }

        /// <summary>
        /// Gets or sets the answer refusing the sender of every message (<c>530 5.7.0 Authentication required</c>), as a
        /// server answers whose account or sender address the cabinet's settings got wrong; <see langword="null"/>: the
        /// sender is accepted.
        /// </summary>
        public string? SenderRefusal { get; set; }

        /// <summary>
        /// Gets or sets how many messages a connection delivers before <see cref="SenderRefusal"/> applies (a server that
        /// takes only so many per session); 0: from the first.
        /// </summary>
        public int SenderRefusalAfter { get; set; }

        /// <summary>
        /// Gets or sets the answer refusing every sign-in (<c>535 5.7.8 Authentication credentials invalid</c>);
        /// <see langword="null"/>: any sign-in is accepted.
        /// </summary>
        public string? AuthRefusal { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the server announces <c>8BITMIME</c> and <c>SMTPUTF8</c> (RFC 6531), so
        /// MailKit sends internationalized addresses — after its own check of them (review R4-Y01).
        /// </summary>
        public bool Utf8 { get; set; }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            await _serving;
            _listener.Dispose();
            _stop.Dispose();
        }

        /// <summary>
        /// Talks to one client after another until stopped.
        /// </summary>
        /// <returns>A task.</returns>
        private async Task ServeAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_stop.Token);
                }
                catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    return;
                }

                using (client)
                {
                    try
                    {
                        await TalkAsync(client.GetStream());
                    }
                    catch (Exception exception) when (exception is IOException or OperationCanceledException)
                    {
                        // The client went away.
                    }
                }
            }
        }

        /// <summary>
        /// Answers the commands of one connection.
        /// </summary>
        /// <param name="stream">The connection.</param>
        /// <returns>A task.</returns>
        private async Task TalkAsync(NetworkStream stream)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            await using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true, NewLine = "\r\n" };
            await writer.WriteLineAsync("220 odc.test ESMTP");
            var recipient = string.Empty;
            var delivered = 0;
            while (await reader.ReadLineAsync(_stop.Token) is { } line)
            {
                _commands.Enqueue(line);
                var verb = line.Split(' ')[0].ToUpperInvariant();
                switch (verb)
                {
                    case "EHLO":
                        await writer.WriteLineAsync("250-odc.test");
                        if (Utf8)
                        {
                            await writer.WriteLineAsync("250-8BITMIME");
                            await writer.WriteLineAsync("250-SMTPUTF8");
                        }

                        await writer.WriteLineAsync("250 AUTH PLAIN");
                        break;
                    case "AUTH":
                        await writer.WriteLineAsync(AuthRefusal ?? "235 2.7.0 Accepted");
                        break;
                    case "MAIL":
                        var answer = delivered >= SenderRefusalAfter ? SenderRefusal ?? "250 2.1.0 OK" : "250 2.1.0 OK";
                        await writer.WriteLineAsync(answer);
                        if (answer.StartsWith("421", StringComparison.Ordinal))
                        {
                            return;
                        }

                        break;
                    case "RCPT":
                        recipient = line[(line.IndexOf('<', StringComparison.Ordinal) + 1)..line.IndexOf('>', StringComparison.Ordinal)];
                        if (WhenRecipientAsync is { } named)
                        {
                            await named(recipient);
                        }

                        OnRecipient?.Invoke(recipient);
                        if (recipient.StartsWith("hang@", StringComparison.Ordinal))
                        {
                            // Never answers (a server that went quiet): the client waits until it gives up.
                            await Task.Delay(Timeout.Infinite, _stop.Token);
                        }

                        var local = recipient.Split('@')[0];
                        await writer.WriteLineAsync(local switch
                        {
                            _ when !recipient.Split('@')[^1].Contains('.', StringComparison.Ordinal) => $"504 5.5.2 <{recipient}>: Recipient address rejected: need fully-qualified address",
                            _ when local.StartsWith("later", StringComparison.Ordinal) => "450 4.2.1 Try again later",
                            _ when local.StartsWith("never", StringComparison.Ordinal) => "550 5.1.1 No such user",
                            _ when local.StartsWith("full", StringComparison.Ordinal) => "552 5.2.2 Mailbox full",
                            _ when local.StartsWith("relay", StringComparison.Ordinal) => $"554 5.7.1 <{recipient}>: Relay access denied",
                            "closing" => "421 4.3.2 Service shutting down",
                            "dropped" => "550 5.7.1 Blocked",
                            _ => "250 2.1.5 OK",
                        });
                        if (local is "closing" or "dropped")
                        {
                            return;
                        }

                        break;
                    case "DATA":
                        await writer.WriteLineAsync("354 End with a dot");
                        while (await reader.ReadLineAsync(_stop.Token) is { } data && data != ".")
                        {
                        }

                        _delivered.Enqueue(recipient);
                        delivered++;
                        await writer.WriteLineAsync("250 2.0.0 Queued");
                        break;
                    case "NOOP":
                        var probe = ProbeAnswer ?? "250 2.0.0 OK";
                        await writer.WriteLineAsync(probe);
                        if (probe.StartsWith("421", StringComparison.Ordinal))
                        {
                            return;
                        }

                        break;
                    case "QUIT":
                        await writer.WriteLineAsync("221 2.0.0 Bye");
                        return;
                    default:
                        await writer.WriteLineAsync("250 OK");
                        break;
                }
            }
        }
    }

    /// <summary>
    /// Runs something right before the sender claims its batch (the statement with <c>FOR UPDATE SKIP LOCKED</c>), once:
    /// what happens between the sender's reads and its claim.
    /// </summary>
    private sealed class ClaimHook : DbCommandInterceptor
    {
        /// <summary>
        /// Gets or sets what runs before the next claim; <see langword="null"/> once it ran.
        /// </summary>
        public Func<Task>? BeforeClaim { get; set; }

        /// <inheritdoc />
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            if (BeforeClaim is { } before && command.CommandText.Contains("SKIP LOCKED", StringComparison.Ordinal))
            {
                BeforeClaim = null;
                await before();
            }

            return result;
        }
    }

    /// <summary>
    /// A logger of the sender that counts the e-mails it reports as sent.
    /// </summary>
    private sealed partial class SentLog : ILogger<SmtpEmailSender>
    {
        /// <summary>
        /// The number of e-mails sent so far.
        /// </summary>
        private int _sent;

        /// <summary>
        /// Gets the number of e-mails sent so far.
        /// </summary>
        public int Sent => Volatile.Read(ref _sent);

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            var match = SentPattern().Match(formatter(state, exception));
            if (match.Success)
            {
                Interlocked.Add(ref _sent, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
            }
        }

        /// <summary>
        /// The message of a sent batch.
        /// </summary>
        /// <returns>The pattern.</returns>
        [GeneratedRegex(@"^Sent ([0-9]+) e-mail", RegexOptions.CultureInvariant)]
        private static partial Regex SentPattern();
    }
}
