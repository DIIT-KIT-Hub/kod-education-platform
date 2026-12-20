using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// A server that greets a client as PostgreSQL of a given version does and answers every query as a version that does not
/// know a setting (SQLSTATE 42704): the cabinet's servers are never that old, so the refusal of one is tested on its
/// greeting (the protocol's version 3: the startup message, the parameters, the messages with a type and a length).
/// </summary>
internal sealed class OldPostgresServer : IAsyncDisposable
{
    /// <summary>
    /// The listener.
    /// </summary>
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>
    /// Ends the server.
    /// </summary>
    private readonly CancellationTokenSource _stop = new();

    /// <summary>
    /// The version the server tells.
    /// </summary>
    private readonly string _version;

    /// <summary>
    /// The types of the messages clients sent after the greeting.
    /// </summary>
    private readonly List<char> _messages = [];

    /// <summary>
    /// The work of the server.
    /// </summary>
    private readonly Task _work;

    /// <summary>
    /// Initializes a new instance of the <see cref="OldPostgresServer"/> class, listening on a free port.
    /// </summary>
    /// <param name="version">The version it tells, e.g. 13.22.</param>
    public OldPostgresServer(string version)
    {
        _version = version;
        _listener.Start();
        _work = ServeAsync();
    }

    /// <summary>
    /// Gets a connection string to the server. The client reads no types (that would be a query).
    /// </summary>
    public string ConnectionString
        => $"Host=127.0.0.1;Port={((IPEndPoint)_listener.LocalEndpoint).Port};Database=odc;Username=odc;Password=x;SSL Mode=Disable;GSS Encryption Mode=Disable;Pooling=false;Timeout=15;Command Timeout=15;Server Compatibility Mode=NoTypeLoading";

    /// <summary>
    /// Gets what clients asked of the server after its greeting: the types of their messages, without the goodbye.
    /// </summary>
    public IReadOnlyList<char> Asked
    {
        get
        {
            lock (_messages)
            {
                return [.. _messages.Where(static m => m != 'X')];
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Dispose();
        await _work;
        _stop.Dispose();
    }

    /// <summary>
    /// Builds a message of the server.
    /// </summary>
    /// <param name="type">Its type.</param>
    /// <param name="body">Its body.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Message(char type, ReadOnlySpan<byte> body)
    {
        var message = new byte[5 + body.Length];
        message[0] = (byte)type;
        BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(1), 4 + body.Length);
        body.CopyTo(message.AsSpan(5));
        return message;
    }

    /// <summary>
    /// Builds a message that tells one of the server's parameters.
    /// </summary>
    /// <param name="name">The parameter.</param>
    /// <param name="value">Its value.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Parameter(string name, string value) => Message('S', Encoding.UTF8.GetBytes($"{name}\0{value}\0"));

    /// <summary>
    /// Serves one client after another until the server is disposed.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task ServeAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                await ServeAsync(client.GetStream());
            }
            catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // The client went away, or the server ends.
            }
        }
    }

    /// <summary>
    /// Greets a client and refuses whatever it asks.
    /// </summary>
    /// <param name="stream">The connection.</param>
    /// <returns>A task.</returns>
    private async Task ServeAsync(NetworkStream stream)
    {
        // The startup message has no type; a request of encryption (8 bytes) is answered "no".
        var length = new byte[4];
        while (true)
        {
            await stream.ReadExactlyAsync(length, _stop.Token);
            var startup = new byte[BinaryPrimitives.ReadInt32BigEndian(length) - 4];
            await stream.ReadExactlyAsync(startup, _stop.Token);
            if (startup.Length > 4)
            {
                break;
            }

            await stream.WriteAsync("N"u8.ToArray(), _stop.Token);
        }

        byte[] greeting =
        [
            .. Message('R', new byte[4]),
            .. Parameter("server_version", _version),
            .. Parameter("server_encoding", "UTF8"),
            .. Parameter("client_encoding", "UTF8"),
            .. Parameter("integer_datetimes", "on"),
            .. Parameter("standard_conforming_strings", "on"),
            .. Parameter("TimeZone", "UTC"),
            .. Message('K', new byte[8]),
            .. Message('Z', "I"u8),
        ];
        await stream.WriteAsync(greeting, _stop.Token);

        var header = new byte[5];
        while (true)
        {
            await stream.ReadExactlyAsync(header, _stop.Token);
            await stream.ReadExactlyAsync(new byte[BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(1)) - 4], _stop.Token);
            lock (_messages)
            {
                _messages.Add((char)header[0]);
            }

            if (header[0] is (byte)'X')
            {
                return;
            }

            // A simple query, or the end of an extended one.
            if (header[0] is (byte)'Q' or (byte)'S')
            {
                byte[] refusal =
                [
                    .. Message('E', "SERROR\0VERROR\0C42704\0Munrecognized configuration parameter \"idle_session_timeout\"\0\0"u8),
                    .. Message('Z', "I"u8),
                ];
                await stream.WriteAsync(refusal, _stop.Token);
            }
        }
    }
}
