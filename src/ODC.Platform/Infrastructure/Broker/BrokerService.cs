using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Modules;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// The one connection of a process to the broker (registered only when one is configured): publishes what
/// <see cref="BrokerOutgoing"/> holds — the pointers with the broker's confirmation, the signals without —, listens to
/// the signals through a queue of its own and, in a worker, takes the pointers of the others. The durable objects belong
/// to the operator's definitions file: a missing one is an error of the log and a degraded readiness, never a
/// declaration. A connection that ends, or could not be made, is made again from nothing after a pause that doubles
/// from a second to half a minute.
/// </summary>
/// <param name="options">The settings of the broker.</param>
/// <param name="outbox">The delivery of the outbox.</param>
/// <param name="role">The role of this process.</param>
/// <param name="outgoing">The messages to publish and the state of the connection.</param>
/// <param name="signals">Takes the signals of the other processes.</param>
/// <param name="delivery">Delivers what a pointer names.</param>
/// <param name="throttle">Limits the repeated lines.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
/// <param name="metrics">The cabinet's metrics (none in a container without them).</param>
internal sealed partial class BrokerService(
    IOptions<BrokerOptions> options,
    IOptions<OutboxOptions> outbox,
    IProcessRole role,
    BrokerOutgoing outgoing,
    Signals signals,
    PointerDelivery delivery,
    LogThrottle throttle,
    TimeProvider time,
    ILogger<BrokerService> logger,
    OdcMetrics? metrics = null) : BackgroundService
{
    /// <summary>
    /// The most pointers a worker holds unacknowledged.
    /// </summary>
    internal const ushort Prefetch = 8;

    /// <summary>
    /// The pointers a worker follows at once (those of one database wait for each other).
    /// </summary>
    internal const int Consumers = 4;

    /// <summary>
    /// The most pointers whose confirmation is awaited together.
    /// </summary>
    private const int PublishBatch = 64;

    /// <summary>
    /// The most signals that wait in this process's queue; the oldest go first.
    /// </summary>
    private const int SignalsKept = 1000;

    /// <summary>
    /// How long the broker keeps a signal, in milliseconds.
    /// </summary>
    private const string SignalLifetime = "30000";

    /// <summary>
    /// The pause after a connection that worked ended, and the first one after a failure.
    /// </summary>
    private static readonly TimeSpan ShortestPause = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The longest pause between two tries to connect.
    /// </summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The longest wait for the broker's confirmation; without it the connection is made again.
    /// </summary>
    private static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Whether the last connection was made whole.
    /// </summary>
    private bool _established;

    /// <summary>
    /// Gets a value indicating whether this process takes the pointers of the others: a worker always, a process of every
    /// role only when its requests send pointers.
    /// </summary>
    private bool Consumes => role.RunsBackgroundWork && (role.Role == ProcessRole.Worker || outbox.Value.Delivery == OutboxDeliveryMode.Broker);

    /// <summary>
    /// Gets a value indicating whether this process sends pointers.
    /// </summary>
    private bool Publishes => role.AnswersRequests && outbox.Value.Delivery == OutboxDeliveryMode.Broker;

    /// <summary>
    /// Gets the role as the names of the connection and of the queue say it.
    /// </summary>
    private string RoleName => role.Role switch
    {
        ProcessRole.Web => "web",
        ProcessRole.Worker => "worker",
        ProcessRole.Auth => "auth",
        _ => "all",
    };

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        outgoing.Started();
        var pause = ShortestPause;
        while (!stoppingToken.IsCancellationRequested)
        {
            _established = false;
            try
            {
                var reason = await RunAsync(stoppingToken);
                LogLost(logger, reason);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (throttle.Count("broker-connection") is { } count)
                {
                    LogFailed(logger, count, exception);
                }
            }

            if (_established)
            {
                pause = ShortestPause;
            }

            await Task.Delay(pause, time, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            pause = pause * 2 < LongestPause ? pause * 2 : LongestPause;
        }
    }

    /// <summary>
    /// Opens a channel whose end ends the connection's round.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="confirms">Whether every message published is confirmed by the broker.</param>
    /// <param name="lost">Completed when the channel ends.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The channel; it is closed with its connection.</returns>
    private static async Task<IChannel> OpenChannelAsync(IConnection connection, bool confirms, TaskCompletionSource<string> lost, CancellationToken cancellationToken)
    {
        var channel = await connection.CreateChannelAsync(new CreateChannelOptions(confirms, confirms), cancellationToken);
        channel.ChannelShutdownAsync += (_, reason) =>
        {
            lost.TrySetResult(reason.ReplyText);
            return Task.CompletedTask;
        };
        return channel;
    }

    /// <summary>
    /// Makes a consumer whose removal by the broker (its queue was deleted) ends the connection's round.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="lost">Completed when the broker removes the consumer.</param>
    /// <returns>The consumer.</returns>
    private static AsyncEventingBasicConsumer ConsumerOf(IChannel channel, TaskCompletionSource<string> lost)
    {
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.UnregisteredAsync += (_, _) =>
        {
            lost.TrySetResult("The broker removed a consumer.");
            return Task.CompletedTask;
        };
        return consumer;
    }

    /// <summary>
    /// Logs a connection made whole.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The broker.</param>
    /// <param name="port">Its port.</param>
    /// <param name="role">The role of this process.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Connected to the broker {Host}:{Port} as {Role}")]
    private static partial void LogConnected(ILogger logger, string host, int port, string role);

    /// <summary>
    /// Logs a connection that ended.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">Why.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The connection to the broker ended: {Reason}")]
    private static partial void LogLost(ILogger logger, string reason);

    /// <summary>
    /// Logs a connection that could not be made or failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many times since the last line.</param>
    /// <param name="exception">The last failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The broker is not usable ({Count} time(s) since the last line)")]
    private static partial void LogFailed(ILogger logger, int count, Exception exception);

    /// <summary>
    /// Logs messages of the delivery queue that are no pointers.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} message(s) of the delivery queue are no pointers and went to the dead letters")]
    private static partial void LogUnreadable(ILogger logger, int count);

    /// <summary>
    /// Makes a connection with everything this process needs and keeps it until it ends.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token of the process.</param>
    /// <returns>Why it ended.</returns>
    private async Task<string> RunAsync(CancellationToken cancellationToken)
    {
        var lost = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = await BrokerConnections.FactoryOf(options.Value).CreateConnectionAsync($"odc-{RoleName}", cancellationToken);
        connection.ConnectionShutdownAsync += (_, reason) =>
        {
            lost.TrySetResult(reason.ReplyText);
            return Task.CompletedTask;
        };

        using var work = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var tasks = new List<Task>();
        try
        {
            if (Publishes)
            {
                var pointers = await OpenChannelAsync(connection, confirms: true, lost, cancellationToken);
                await pointers.ExchangeDeclarePassiveAsync(BrokerNames.OutboxExchange, cancellationToken);
                tasks.Add(PublishPointersAsync(pointers, work.Token));
            }

            var hints = await OpenChannelAsync(connection, confirms: false, lost, cancellationToken);
            await hints.ExchangeDeclarePassiveAsync(BrokerNames.SignalsExchange, cancellationToken);
            tasks.Add(PublishSignalsAsync(hints, work.Token));
            await ListenAsync(connection, lost, cancellationToken);
            if (Consumes)
            {
                await ConsumeAsync(connection, lost, tasks, work.Token);
            }

            _established = true;
            outgoing.Connected();
            LogConnected(logger, options.Value.Host, options.Value.Port, RoleName);

            Task[] watched = [lost.Task, .. tasks];
            var ended = await Task.WhenAny(watched).WaitAsync(cancellationToken);

            // A loop that failed says why; the end of the connection only has its reason.
            await ended;
            return await lost.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            outgoing.Disconnected();
            await work.CancelAsync();
            await Task.WhenAll(tasks).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    /// <summary>
    /// Publishes the pointers that wait, some at a time, and awaits the broker's confirmations.
    /// </summary>
    /// <param name="channel">The channel with confirmations.</param>
    /// <param name="cancellationToken">The cancellation token of the connection's round.</param>
    /// <returns>A task.</returns>
    private async Task PublishPointersAsync(IChannel channel, CancellationToken cancellationToken)
    {
        while (await outgoing.Pointers.WaitToReadAsync(cancellationToken))
        {
            var publishing = new List<Task>(PublishBatch);
            while (publishing.Count < PublishBatch && outgoing.Pointers.TryRead(out var message))
            {
                publishing.Add(PublishPointerAsync(channel, message, cancellationToken));
            }

            await Task.WhenAll(publishing);
        }
    }

    /// <summary>
    /// Publishes a pointer in a span that continues the trace of the request, and waits until a queue of the broker has it.
    /// </summary>
    /// <param name="channel">The channel with confirmations.</param>
    /// <param name="message">The pointer.</param>
    /// <param name="cancellationToken">The cancellation token of the connection's round.</param>
    /// <returns>A task that fails only when the channel can no longer be used.</returns>
    private async Task PublishPointerAsync(IChannel channel, OutgoingMessage message, CancellationToken cancellationToken)
    {
        using var activity = ActivityContext.TryParse(message.TraceParent, null, out var parent)
            ? OdcTelemetry.Source.StartActivity($"publish {BrokerNames.OutboxExchange}", ActivityKind.Producer, parent)
            : null;
        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag("messaging.system", "rabbitmq");
            activity.SetTag("messaging.operation.type", "send");
            activity.SetTag("messaging.destination.name", BrokerNames.OutboxExchange);
            activity.SetTag("messaging.message.id", message.MessageId);
        }

        var properties = new BasicProperties
        {
            ContentType = BrokerNames.ContentType,
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = message.MessageId,
            Type = BrokerNames.PointerType,
            AppId = outgoing.Instance,
            UserId = options.Value.UserName,
        };

        // Written out: nothing propagates the trace by itself (ClosedPropagator), and the broker is the cabinet's own.
        if ((activity?.Id ?? message.TraceParent) is { } traceParent)
        {
            properties.Headers = new Dictionary<string, object?>(StringComparer.Ordinal) { [BrokerNames.TraceParentHeader] = traceParent };
        }

        try
        {
            await channel.BasicPublishAsync(BrokerNames.OutboxExchange, BrokerNames.DeliverKey, mandatory: true, properties, message.Body, cancellationToken)
                .AsTask()
                .WaitAsync(ConfirmTimeout, time, cancellationToken);
            metrics?.RecordBrokerPublished(BrokerOutgoing.PointerKind, "published");
        }
        catch (PublishException exception)
        {
            // Refused (the queue is full) or returned (no queue is bound): this pointer alone.
            OdcTelemetry.Fail(activity, "refused");
            outgoing.PointerLost("failed", exception);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            OdcTelemetry.Fail(activity, exception.GetType().Name);
            outgoing.PointerLost("failed", exception);
            throw;
        }
    }

    /// <summary>
    /// Publishes the signals that wait; nobody confirms them.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="cancellationToken">The cancellation token of the connection's round.</param>
    /// <returns>A task.</returns>
    private async Task PublishSignalsAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await foreach (var message in outgoing.Signals.ReadAllAsync(cancellationToken))
        {
            var properties = new BasicProperties
            {
                ContentType = BrokerNames.ContentType,
                DeliveryMode = DeliveryModes.Transient,
                Type = BrokerNames.SignalType,
                AppId = outgoing.Instance,
                UserId = options.Value.UserName,
                Expiration = SignalLifetime,
            };
            await channel.BasicPublishAsync(BrokerNames.SignalsExchange, string.Empty, mandatory: false, properties, message.Body, cancellationToken);
            metrics?.RecordBrokerPublished(BrokerOutgoing.SignalKind, "published");
        }
    }

    /// <summary>
    /// Declares this process's own queue of signals, which goes with the connection, and listens to it.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="lost">Completed when the queue or its channel ends.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task ListenAsync(IConnection connection, TaskCompletionSource<string> lost, CancellationToken cancellationToken)
    {
        var channel = await OpenChannelAsync(connection, confirms: false, lost, cancellationToken);
        var queue = $"{BrokerNames.SignalsQueuePrefix}{RoleName}.{RandomNumberGenerator.GetHexString(16, lowercase: true)}";
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal) { ["x-max-length"] = SignalsKept };
        await channel.QueueDeclareAsync(queue, durable: false, exclusive: true, autoDelete: true, arguments, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(queue, BrokerNames.SignalsExchange, string.Empty, cancellationToken: cancellationToken);
        var consumer = ConsumerOf(channel, lost);
        consumer.ReceivedAsync += (sender, message) =>
        {
            _ = signals.Receive(message.Body, message.BasicProperties.AppId);
            return Task.CompletedTask;
        };
        await channel.BasicConsumeAsync(queue, autoAck: true, consumer, cancellationToken);
    }

    /// <summary>
    /// Takes the pointers of the delivery queue and starts the loops that follow them.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="lost">Completed when the queue or its channel ends.</param>
    /// <param name="tasks">Gets the loops.</param>
    /// <param name="cancellationToken">The cancellation token of the connection's round.</param>
    /// <returns>A task.</returns>
    private async Task ConsumeAsync(IConnection connection, TaskCompletionSource<string> lost, List<Task> tasks, CancellationToken cancellationToken)
    {
        var channel = await OpenChannelAsync(connection, confirms: false, lost, cancellationToken);
        await channel.QueueDeclarePassiveAsync(BrokerNames.DeliverQueue, cancellationToken);
        await channel.BasicQosAsync(0, Prefetch, global: false, cancellationToken);

        // Never more than Prefetch: the broker sends the next one only for an acknowledgement.
        var taken = Channel.CreateUnbounded<(ulong Tag, OutboxPointer Pointer)>();
        for (var index = 0; index < Consumers; index++)
        {
            tasks.Add(FollowPointersAsync(channel, taken.Reader, cancellationToken));
        }

        var consumer = ConsumerOf(channel, lost);
        consumer.ReceivedAsync += async (sender, message) =>
        {
            // The body belongs to the client and is read before this handler returns.
            if (OutboxPointer.Read(message.Body) is { } pointer)
            {
                _ = taken.Writer.TryWrite((message.DeliveryTag, pointer));
                return;
            }

            metrics?.RecordBrokerConsumed("unreadable");
            if (throttle.Count("broker-pointer-unreadable") is { } count)
            {
                LogUnreadable(logger, count);
            }

            await channel.BasicRejectAsync(message.DeliveryTag, requeue: false, cancellationToken);
        };
        await channel.BasicConsumeAsync(BrokerNames.DeliverQueue, autoAck: false, consumer, cancellationToken);
    }

    /// <summary>
    /// Follows pointers one after another. Each is acknowledged whatever became of its messages; one interrupted by the
    /// end of the process or of the connection is not, and the broker gives it to a worker again.
    /// </summary>
    /// <param name="channel">The channel they came from.</param>
    /// <param name="taken">The pointers.</param>
    /// <param name="cancellationToken">The cancellation token of the connection's round.</param>
    /// <returns>A task.</returns>
    private async Task FollowPointersAsync(IChannel channel, ChannelReader<(ulong Tag, OutboxPointer Pointer)> taken, CancellationToken cancellationToken)
    {
        await foreach (var (tag, pointer) in taken.ReadAllAsync(cancellationToken))
        {
            await delivery.DeliverAsync(pointer, cancellationToken);
            await channel.BasicAckAsync(tag, multiple: false, cancellationToken);
        }
    }
}
