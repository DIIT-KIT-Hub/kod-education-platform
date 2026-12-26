using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ODC.Platform.UnitTests.Infrastructure.Scanning;

/// <summary>
/// A stand-in for clamd on the loopback address: it reads the commands as the daemon does and answers what the test says.
/// </summary>
internal sealed class FakeClamd : IAsyncDisposable
{
    /// <summary>
    /// The listening socket.
    /// </summary>
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>
    /// Ends the connections when the test ends.
    /// </summary>
    private readonly CancellationTokenSource _stop = new();

    /// <summary>
    /// The connections under way.
    /// </summary>
    private readonly ConcurrentBag<Task> _connections = [];

    /// <summary>
    /// Accepts the connections.
    /// </summary>
    private readonly Task _accepting;

    /// <summary>
    /// Initializes a new instance of the <see cref="FakeClamd"/> class, listening on a free port.
    /// </summary>
    public FakeClamd()
    {
        _listener.Start();
        _accepting = AcceptAsync();
    }

    /// <summary>
    /// Gets the port.
    /// </summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>
    /// Gets or sets the answer to a file: the bytes sent, or null for silence.
    /// </summary>
    public Func<byte[], byte[]?> Answer { get; set; } = static _ => "stream: OK\0"u8.ToArray();

    /// <summary>
    /// Gets or sets the answer to a ping.
    /// </summary>
    public byte[] Pong { get; set; } = "PONG\0"u8.ToArray();

    /// <summary>
    /// Gets or sets the answer about the version, or null for silence.
    /// </summary>
    public byte[]? Version { get; set; } = "ClamAV 1.4.1/27500/Thu Dec 24 09:26:38 2026\0"u8.ToArray();

    /// <summary>
    /// Gets or sets after how many bytes of a file the daemon answers its size limit and hangs up.
    /// </summary>
    public int StreamLimit { get; set; } = int.MaxValue;

    /// <summary>
    /// Gets the contents received whole.
    /// </summary>
    public ConcurrentQueue<byte[]> Received { get; } = new();

    /// <summary>
    /// Gets the lengths of the chunks received.
    /// </summary>
    public ConcurrentQueue<int> Chunks { get; } = new();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Dispose();
        await _accepting;
        await Task.WhenAll(_connections);
        _stop.Dispose();
    }

    /// <summary>
    /// Reads a command up to its NUL.
    /// </summary>
    /// <param name="stream">The connection.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The command.</returns>
    private static async Task<string> ReadCommandAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var command = new StringBuilder();
        var one = new byte[1];
        while (true)
        {
            await stream.ReadExactlyAsync(one, cancellationToken);
            if (one[0] == 0)
            {
                return command.ToString();
            }

            command.Append((char)one[0]);
        }
    }

    /// <summary>
    /// Accepts connections until the test ends.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                _connections.Add(ServeAsync(await _listener.AcceptTcpClientAsync(_stop.Token)));
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException or InvalidOperationException)
        {
            // The test ended.
        }
    }

    /// <summary>
    /// Serves a connection.
    /// </summary>
    /// <param name="client">The connection.</param>
    /// <returns>A task.</returns>
    private async Task ServeAsync(TcpClient client)
    {
        using var connection = client;
        try
        {
            var stream = connection.GetStream();
            var command = await ReadCommandAsync(stream, _stop.Token);
            var answer = command switch
            {
                "zPING" => Pong,
                "zVERSION" => Version,
                "zINSTREAM" => await ReadFileAsync(stream),
                _ => "UNKNOWN COMMAND\0"u8.ToArray(),
            };
            if (answer is null)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, _stop.Token);
                return;
            }

            await stream.WriteAsync(answer, _stop.Token);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            // The client hung up, or the test ended.
        }
    }

    /// <summary>
    /// Reads a file in its chunks.
    /// </summary>
    /// <param name="stream">The connection.</param>
    /// <returns>The answer.</returns>
    private async Task<byte[]?> ReadFileAsync(NetworkStream stream)
    {
        using var content = new MemoryStream();
        var prefix = new byte[4];
        while (true)
        {
            await stream.ReadExactlyAsync(prefix, _stop.Token);
            var length = BinaryPrimitives.ReadInt32BigEndian(prefix);
            if (length == 0)
            {
                break;
            }

            Chunks.Enqueue(length);
            if (content.Length + length > StreamLimit)
            {
                return "INSTREAM size limit exceeded. ERROR\0"u8.ToArray();
            }

            var chunk = new byte[length];
            await stream.ReadExactlyAsync(chunk, _stop.Token);
            await content.WriteAsync(chunk, _stop.Token);
        }

        var file = content.ToArray();
        Received.Enqueue(file);
        return Answer(file);
    }
}
