using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Email;

namespace ODC.UnitTests.Platform.Infrastructure.Email;

/// <summary>
/// The e-mail outbox (requests never wait for the mail server; nothing is queued without settings) and the background
/// sender writing to a pickup directory (what developers and the activation tests read).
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
    public void Without_a_server_or_sender_address_e_mail_is_off_and_nothing_is_queued()
    {
        var outbox = Outbox(new EmailOptions { Host = "smtp.example.com" });

        outbox.Enqueue(Message("a@example.com"));

        Assert.False(outbox.IsEnabled);
        Assert.False(outbox.Reader.TryRead(out _));
    }

    [Theory]
    [InlineData("smtp.example.com", "cabinet@example.com", null, true)]
    [InlineData(null, null, "mail", true)]
    [InlineData(" ", "cabinet@example.com", null, false)]
    [InlineData("smtp.example.com", " ", null, false)]
    [InlineData(null, null, " ", false)]
    public void E_mail_is_on_with_a_server_and_sender_or_a_pickup_directory(string? host, string? from, string? pickup, bool enabled)
    {
        Assert.Equal(enabled, Outbox(new EmailOptions { Host = host, FromAddress = from, PickupDirectory = pickup }).IsEnabled);
    }

    [Fact]
    public void Messages_are_queued_in_order()
    {
        var outbox = Outbox(Pickup());

        outbox.Enqueue(Message("a@example.com"));
        outbox.Enqueue(Message("b@example.com"));

        Assert.True(outbox.Reader.TryRead(out var first));
        Assert.True(outbox.Reader.TryRead(out var second));
        Assert.Equal(["a@example.com", "b@example.com"], [first!.To, second!.To]);
    }

    [Fact]
    public void Ten_thousand_messages_are_all_kept_without_blocking_a_request()
    {
        var outbox = Outbox(Pickup());

        for (var i = 0; i < 10_000; i++)
        {
            outbox.Enqueue(Message($"{i}@example.com"));
        }

        Assert.True(outbox.Reader.TryRead(out var oldest));
        Assert.Equal("0@example.com", oldest!.To);
        var rest = 0;
        while (outbox.Reader.TryRead(out _))
        {
            rest++;
        }

        Assert.Equal(9_999, rest);
    }

    [Fact]
    public void A_queued_message_is_encrypted_at_rest()
    {
        var outbox = Outbox(Pickup());
        var message = Message("a@example.com") with { Text = "Код активації 123456" };

        var payload = outbox.Seal(message);

        Assert.DoesNotContain("123456", System.Text.Encoding.UTF8.GetString(payload), StringComparison.Ordinal);
        Assert.Equal(message, outbox.Open(payload));
    }

    [Fact]
    public void A_null_message_is_a_programming_error()
    {
        Assert.Throws<ArgumentNullException>(() => Outbox(Pickup()).Enqueue(null!));
    }

    [Fact]
    public async Task The_sender_writes_each_message_as_an_automatic_e_mail_into_the_pickup_directory()
    {
        var options = Pickup();
        options.FromAddress = "cabinet@example.com";
        options.FromName = "Кабінет";
        var outbox = Outbox(options);
        outbox.Enqueue(new EmailMessage("ivan@example.com", "Іван Петренко", "Код активації", "<p>Код: <b>123456</b></p>", "Код: 123456"));
        outbox.Enqueue(Message("olena@example.com"));

        var files = await SendAsync(outbox, options, 2);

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
        var options = Pickup();
        var outbox = Outbox(options);
        outbox.Enqueue(Message("a@example.com"));

        var file = Assert.Single(await SendAsync(outbox, options, 1));

        Assert.Equal("no-reply@localhost", MimeMessage.Load(file, Token).From.Mailboxes.Single().Address);
    }

    [Fact]
    public async Task A_relative_pickup_directory_is_resolved_against_the_content_root()
    {
        var options = Pickup();
        var outbox = Outbox(options);
        outbox.Enqueue(Message("a@example.com"));

        var file = Assert.Single(await SendAsync(outbox, options, 1));

        Assert.StartsWith(Path.Combine(_folder.Path, "mail"), file, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_message_is_sent_kept_for_a_later_attempt_or_dropped_by_the_answer_of_the_mail_server()
    {
        database.Reset();
        await using var server = new FakeSmtpServer();
        var options = Smtp(server.Port);
        options.UserName = "cabinet";
        options.Password = "secret";
        var outbox = Outbox(options);
        foreach (var to in new[] { "ok@example.com", "later@example.com", "never@example.com" })
        {
            outbox.Enqueue(Message(to));
        }

        var left = await RunUntilAsync(outbox, options, static rows => rows is [{ Attempts: > 0 }], "the e-mail refused for now left");

        // Sent: gone; refused for now (4xx): kept with its error and a pause; refused for good (5xx): gone.
        var later = Assert.Single(left);
        Assert.Equal((1, "SmtpCommandException 450", (DateTimeOffset?)null), (later.Attempts, later.LastError, later.FailedAt));
        Assert.True(later.NextAttemptAt > DateTimeOffset.UtcNow);
        Assert.Equal(["ok@example.com"], server.Delivered);
        Assert.Contains(server.Commands, static c => c.StartsWith("AUTH PLAIN", StringComparison.Ordinal));
        Assert.Contains(server.Commands, static c => c == "QUIT");
    }

    [Fact]
    public async Task A_mail_server_that_cannot_be_reached_keeps_every_message_for_a_later_attempt()
    {
        database.Reset();
        var options = Smtp(ClosedPort());
        var outbox = Outbox(options);
        outbox.Enqueue(Message("a@example.com"));
        outbox.Enqueue(Message("b@example.com"));

        var left = await RunUntilAsync(outbox, options, static rows => rows.Count == 2 && rows.All(static r => r.Attempts > 0), "both e-mails deferred");

        Assert.All(left, static r => Assert.Equal((1, "SocketException"), (r.Attempts, r.LastError)));
    }

    /// <summary>
    /// A plain message.
    /// </summary>
    /// <param name="to">The recipient.</param>
    /// <returns>The message.</returns>
    private static EmailMessage Message(string to) => new(to, "Отримувач", "Тема", "<p>Текст</p>", "Текст");

    /// <summary>
    /// An outbox with the given settings.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The outbox.</returns>
    private static EmailOutbox Outbox(EmailOptions options) => new(Options.Create(options), new EphemeralDataProtectionProvider(), NullLogger<EmailOutbox>.Instance);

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
    /// Runs the sender until it reports the expected number of e-mails written (a file that merely exists may still be
    /// being written).
    /// </summary>
    /// <param name="outbox">The outbox with the queued messages.</param>
    /// <param name="options">The settings.</param>
    /// <param name="count">The expected number of files.</param>
    /// <returns>The written files.</returns>
    private async Task<string[]> SendAsync(EmailOutbox outbox, EmailOptions options, int count)
    {
        database.Reset();
        var log = new SentLog();
        await using var services = new ServiceCollection()
            .AddDbContext<MasterDbContext>(o => database.UseMaster(o))
            .BuildServiceProvider();
        using var sender = new SmtpEmailSender(outbox, services.GetRequiredService<IServiceScopeFactory>(), Options.Create(options), _folder.Environment, TimeProvider.System, log);
        await sender.StartAsync(Token);
        await Eventually.UntilAsync(() => log.Sent >= count, TimeSpan.FromSeconds(10), $"{count} e-mails sent");

        await sender.StopAsync(Token);
        var folder = Path.Combine(_folder.Path, "mail");
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.eml") : [];
        Assert.Equal(count, files.Length);
        return files;
    }

    /// <summary>
    /// Runs the sender until the queued e-mails in the table satisfy a condition.
    /// </summary>
    /// <param name="outbox">The outbox with the queued messages.</param>
    /// <param name="options">The settings.</param>
    /// <param name="done">The condition on the rows of the table.</param>
    /// <param name="what">What is awaited.</param>
    /// <returns>The rows left in the table.</returns>
    private async Task<List<OutboxEmail>> RunUntilAsync(EmailOutbox outbox, EmailOptions options, Func<List<OutboxEmail>, bool> done, string what)
    {
        await using var services = new ServiceCollection()
            .AddDbContext<MasterDbContext>(o => database.UseMaster(o))
            .BuildServiceProvider();
        using var sender = new SmtpEmailSender(outbox, services.GetRequiredService<IServiceScopeFactory>(), Options.Create(options), _folder.Environment, TimeProvider.System, NullLogger<SmtpEmailSender>.Instance);
        await sender.StartAsync(Token);
        var rows = await Eventually.GetAsync(
            async () =>
            {
                await using var scope = services.CreateAsyncScope();
                var queued = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().OutboxEmails.AsNoTracking().ToListAsync(Token);
                return done(queued) ? queued : null;
            },
            TimeSpan.FromSeconds(15),
            what);
        await sender.StopAsync(Token);
        return rows;
    }

    /// <summary>
    /// A plain SMTP server on this machine that answers by the recipient: an address starting with <c>later</c> is
    /// refused for now (450), one starting with <c>never</c> for good (550), the others are accepted. It accepts any
    /// sign-in and remembers the commands and the recipients of the delivered messages.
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
            while (await reader.ReadLineAsync(_stop.Token) is { } line)
            {
                _commands.Enqueue(line);
                var verb = line.Split(' ')[0].ToUpperInvariant();
                switch (verb)
                {
                    case "EHLO":
                        await writer.WriteLineAsync("250-odc.test");
                        await writer.WriteLineAsync("250 AUTH PLAIN");
                        break;
                    case "AUTH":
                        await writer.WriteLineAsync("235 2.7.0 Accepted");
                        break;
                    case "RCPT":
                        recipient = line[(line.IndexOf('<', StringComparison.Ordinal) + 1)..line.IndexOf('>', StringComparison.Ordinal)];
                        await writer.WriteLineAsync(recipient.Split('@')[0] switch
                        {
                            "later" => "450 4.2.1 Try again later",
                            "never" => "550 5.1.1 No such user",
                            _ => "250 2.1.5 OK",
                        });
                        break;
                    case "DATA":
                        await writer.WriteLineAsync("354 End with a dot");
                        while (await reader.ReadLineAsync(_stop.Token) is { } data && data != ".")
                        {
                        }

                        _delivered.Enqueue(recipient);
                        await writer.WriteLineAsync("250 2.0.0 Queued");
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
