using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Modules;
using ODC.Platform.UnitTests.Infrastructure.Outbox;
using RabbitMQ.Client;

namespace ODC.Platform.UnitTests.Infrastructure.Broker;

/// <summary>
/// Two processes over a real RabbitMQ: <c>ODC_TEST_BROKER</c> holds the AMQP address of a virtual host that is there for
/// the tests alone (<c>amqp://user:password@host:5672/odc-tests</c>). The tests declare the cabinet's objects in it and
/// delete them at the end, so they refuse the cabinet's own virtual host.
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class RealBrokerTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IAsyncLifetime
{
    /// <summary>
    /// The exchange of the dead letters.
    /// </summary>
    private const string Dead = "odc.dead";

    /// <summary>
    /// The longest wait for what another process does.
    /// </summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(30);

    /// <summary>
    /// What the reactions did, wherever they ran.
    /// </summary>
    private readonly OutboxTests.Journal _journal = new();

    /// <summary>
    /// The settings of the broker.
    /// </summary>
    private BrokerOptions _options = new();

    /// <summary>
    /// The test's own connection.
    /// </summary>
    private IConnection? _connection;

    /// <summary>
    /// The test's own channel.
    /// </summary>
    private IChannel? _channel;

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the test's own channel.
    /// </summary>
    private IChannel Channel => _channel ?? throw new InvalidOperationException("The test has no broker.");

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        var address = Environment.GetEnvironmentVariable("ODC_TEST_BROKER");
        if (string.IsNullOrWhiteSpace(address))
        {
            // The tests skip themselves (Connected).
            return;
        }

        var uri = new Uri(address);
        var secure = string.Equals(uri.Scheme, "amqps", StringComparison.OrdinalIgnoreCase);
        var account = uri.UserInfo.Split(':', 2);
        var port = secure ? 5671 : 5672;
        _options = new BrokerOptions
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : port,
            VirtualHost = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            UserName = Uri.UnescapeDataString(account[0]),
            Password = Uri.UnescapeDataString(account.Length > 1 ? account[1] : string.Empty),
            UseTls = secure,
        };
        Assert.False(_options.VirtualHost is "" or "odc", "ODC_TEST_BROKER must name a virtual host of the tests alone, never the cabinet's.");

        _connection = await BrokerConnections.FactoryOf(_options).CreateConnectionAsync("odc-tests", Token);
        _channel = await _connection.CreateChannelAsync(cancellationToken: Token);
        await DeleteObjectsAsync();
        await _channel.ExchangeDeclareAsync(Dead, ExchangeType.Fanout, durable: true, autoDelete: false, cancellationToken: Token);
        await _channel.QueueDeclareAsync(Dead, durable: true, exclusive: false, autoDelete: false, cancellationToken: Token);
        await _channel.QueueBindAsync(Dead, Dead, string.Empty, cancellationToken: Token);
        await _channel.ExchangeDeclareAsync(BrokerNames.SignalsExchange, ExchangeType.Fanout, durable: true, autoDelete: false, cancellationToken: Token);
        await _channel.ExchangeDeclareAsync(BrokerNames.OutboxExchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: Token);
        await DeclareDeliveryAsync();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            if (_channel is not null)
            {
                await DeleteObjectsAsync();
                await _channel.DisposeAsync();
            }

            await _connection.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_request_of_one_process_is_reacted_to_once_by_two_workers()
    {
        RequireBroker();
        database.Reset();
        await using var web = Process(ProcessRole.Web);
        await using var worker = Process(ProcessRole.Worker);
        await using var another = Process(ProcessRole.Worker);
        await StartAsync(web, worker, another);
        List<Guid> people = [.. Enumerable.Range(0, 20).Select(static _ => Guid.NewGuid())];

        foreach (var person in people)
        {
            Assert.True((await web.SendAsync(new OutboxTests.Leave(person))).IsSuccess);
        }

        await UntilAsync(async () =>
        {
            await using var check = new MasterDbContext(database.MasterOptions);
            return await check.Set<OutboxMessage>().CountAsync(static m => m.ProcessedAt != null, Token) == people.Count;
        });
        Assert.Equal(people.Count * 2, _journal.Entries.Count);
        Assert.Equal(people.Count * 2, _journal.Entries.Distinct(StringComparer.Ordinal).Count());
        Assert.False(web.Outgoing.FailedRecently);
        await StopAsync(web, worker, another);
    }

    [Fact]
    public async Task What_is_no_pointer_goes_to_the_dead_letters_and_a_pointer_to_nothing_is_taken()
    {
        RequireBroker();
        database.Reset();
        await using var worker = Process(ProcessRole.Worker);
        await StartAsync(worker);

        await SendAsync(new OutboxPointer(null, Guid.NewGuid(), [Guid.NewGuid()]).ToBody());
        await SendAsync(new OutboxPointer(Guid.NewGuid(), Guid.NewGuid(), [Guid.NewGuid()]).ToBody());
        await SendAsync(Encoding.UTF8.GetBytes("not a pointer"));

        await UntilAsync(async () => (await Channel.QueueDeclarePassiveAsync(Dead, Token)).MessageCount == 1);
        await StopAsync(worker);
        var letter = await Channel.BasicGetAsync(Dead, autoAck: true, Token);
        Assert.Equal("not a pointer", Encoding.UTF8.GetString(letter!.Body.Span));
        Assert.Empty(_journal.Entries);
    }

    [Fact]
    public async Task A_signal_reaches_every_other_process_and_a_lost_connection_is_made_again()
    {
        RequireBroker();
        await using var web = Process(ProcessRole.Web);
        await using var worker = Process(ProcessRole.Worker);
        await StartAsync(web, worker);
        var own = 0;
        var received = 0;
        using var mine = web.Signals.Subscribe(SignalNames.EmailQueued, _ => Interlocked.Increment(ref own));
        using var theirs = worker.Signals.Subscribe(SignalNames.EmailQueued, _ => Interlocked.Increment(ref received));

        web.Signals.Publish(SignalNames.EmailQueued);
        await UntilAsync(() => Task.FromResult(Volatile.Read(ref received) == 1));
        Assert.Equal(0, Volatile.Read(ref own));

        // The delivery queue goes away: the worker's consumer with it, and it connects again once the queue is back.
        await Channel.QueueDeleteAsync(BrokerNames.DeliverQueue, cancellationToken: Token);
        await UntilAsync(() => Task.FromResult(!worker.Outgoing.IsConnected));
        await DeclareDeliveryAsync();
        await UntilAsync(() => Task.FromResult(worker.Outgoing.IsConnected));
        await StopAsync(web, worker);
    }

    /// <summary>
    /// Skips a test without a broker.
    /// </summary>
    private static void RequireBroker()
        => Required.SkipWhen(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ODC_TEST_BROKER")), "ODC_TEST_BROKER does not name a RabbitMQ of the tests.");

    /// <summary>
    /// Waits until something another process does has happened.
    /// </summary>
    /// <param name="happened">Whether it has.</param>
    /// <returns>A task.</returns>
    private static async Task UntilAsync(Func<Task<bool>> happened)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(Longest);
        while (!await happened())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
        }
    }

    /// <summary>
    /// Starts processes and waits until they are connected.
    /// </summary>
    /// <param name="processes">The processes.</param>
    /// <returns>A task.</returns>
    private static async Task StartAsync(params BrokerProcess[] processes)
    {
        foreach (var process in processes)
        {
            await process.Connection.StartAsync(Token);
        }

        await UntilAsync(() => Task.FromResult(processes.All(static process => process.Outgoing.IsConnected)));
    }

    /// <summary>
    /// Stops processes: what they took and did not finish goes back to the queue.
    /// </summary>
    /// <param name="processes">The processes.</param>
    /// <returns>A task.</returns>
    private static async Task StopAsync(params BrokerProcess[] processes)
    {
        foreach (var process in processes)
        {
            await process.Connection.StopAsync(Token);
        }
    }

    /// <summary>
    /// Makes a process.
    /// </summary>
    /// <param name="role">Its role.</param>
    /// <returns>The process.</returns>
    private BrokerProcess Process(ProcessRole role) => new(database, role, TimeProvider.System, _journal, _options);

    /// <summary>
    /// Publishes a body to the workers past the cabinet.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <returns>A task.</returns>
    private async Task SendAsync(byte[] body)
        => await Channel.BasicPublishAsync(BrokerNames.OutboxExchange, BrokerNames.DeliverKey, mandatory: true, new BasicProperties(), body, Token);

    /// <summary>
    /// Declares the queue the workers read, as the operator's definitions file does.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task DeclareDeliveryAsync()
    {
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["x-queue-type"] = "quorum",
            ["x-delivery-limit"] = 5,
            ["x-dead-letter-exchange"] = Dead,
        };
        await Channel.QueueDeclareAsync(BrokerNames.DeliverQueue, durable: true, exclusive: false, autoDelete: false, arguments, cancellationToken: Token);
        await Channel.QueueBindAsync(BrokerNames.DeliverQueue, BrokerNames.OutboxExchange, BrokerNames.DeliverKey, cancellationToken: Token);
    }

    /// <summary>
    /// Deletes the objects of the tests (one that is not there is no failure).
    /// </summary>
    /// <returns>A task.</returns>
    private async Task DeleteObjectsAsync()
    {
        foreach (var queue in (string[])[BrokerNames.DeliverQueue, Dead])
        {
            await Channel.QueueDeleteAsync(queue, cancellationToken: CancellationToken.None);
        }

        foreach (var exchange in (string[])[BrokerNames.OutboxExchange, BrokerNames.SignalsExchange, Dead])
        {
            await Channel.ExchangeDeleteAsync(exchange, cancellationToken: CancellationToken.None);
        }
    }
}
