using System.Buffers;
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// A ClamAV daemon (<c>clamd</c>) over TCP: a connection per file, the command <c>zINSTREAM</c>, the content in chunks
/// with their length in front, a chunk of zero length and one answer ended by a NUL. Only the exact answer «OK» to a file
/// sent whole makes it clean; an error, a limit of the daemon, a cut-off or unknown answer means it was not scanned. The
/// host is the operator's setting, not an address a person typed, so it may be this machine or a private network.
/// </summary>
/// <param name="options">The settings.</param>
/// <param name="time">The clock of the deadlines.</param>
internal sealed class ClamAvScanner(IOptions<AntivirusOptions> options, TimeProvider time) : IFileScanner, IDisposable
{
    /// <summary>
    /// The largest chunk of content sent at once.
    /// </summary>
    internal const int ChunkLength = 64 * 1024;

    /// <summary>
    /// The longest answer read (an answer is a line with the name of the malware).
    /// </summary>
    internal const int MaxReplyLength = 1024;

    /// <summary>
    /// The length in front of every chunk: four bytes, big-endian.
    /// </summary>
    private const int PrefixLength = sizeof(uint);

    /// <summary>
    /// The longest name of malware kept.
    /// </summary>
    private const int MaxSignatureLength = 128;

    /// <summary>
    /// What an answer about a streamed file begins with.
    /// </summary>
    private const string ReplyStart = "stream: ";

    /// <summary>
    /// What an answer about found malware ends with.
    /// </summary>
    private const string FoundEnd = " FOUND";

    /// <summary>
    /// What clamd names a file it gave up at one of its limits instead of a name of malware (<c>AlertExceedsMax</c>).
    /// </summary>
    private const string LimitsExceeded = "Heuristics.Limits.Exceeded";

    /// <summary>
    /// The longest a connection may take to open.
    /// </summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The longest a ping may take: well below what the whole readiness check is given.
    /// </summary>
    private static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The command that scans what follows.
    /// </summary>
    private static readonly byte[] ScanCommand = "zINSTREAM\0"u8.ToArray();

    /// <summary>
    /// The command that asks whether the daemon answers.
    /// </summary>
    private static readonly byte[] PingCommand = "zPING\0"u8.ToArray();

    /// <summary>
    /// The command that asks for the version of the daemon and of its signatures.
    /// </summary>
    private static readonly byte[] VersionCommand = "zVERSION\0"u8.ToArray();

    /// <summary>
    /// The chunk that ends the content.
    /// </summary>
    private static readonly byte[] EndOfContent = new byte[PrefixLength];

    /// <summary>
    /// The settings.
    /// </summary>
    private readonly AntivirusOptions _options = options.Value;

    /// <summary>
    /// The scans under way.
    /// </summary>
    private readonly SemaphoreSlim _lane = new(options.Value.MaxConcurrentScans, options.Value.MaxConcurrentScans);

    /// <inheritdoc />
    public bool IsConfigured => true;

    /// <summary>
    /// Gets or sets how long a file waits for its turn (the tests shorten it).
    /// </summary>
    internal TimeSpan LaneWait { get; set; } = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();

    /// <inheritdoc />
    public async Task<ScanResult> ScanAsync(Stream content, long length, string kind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (length > _options.MaxScanBytes)
        {
            return TooLarge();
        }

        if (!await _lane.WaitAsync(LaneWait, cancellationToken))
        {
            return ScanResult.Unavailable("every scan of this server is busy");
        }

        try
        {
            return await BoundedAsync(TimeSpan.FromSeconds(_options.TimeoutSeconds), token => ExchangeAsync(content, token), ScanResult.Unavailable, cancellationToken);
        }
        finally
        {
            _lane.Release();
        }
    }

    /// <inheritdoc />
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
        => BoundedAsync(PingTimeout, PingAsync, static _ => false, cancellationToken);

    /// <inheritdoc />
    public Task<ScannerVersion?> FindVersionAsync(CancellationToken cancellationToken)
        => BoundedAsync(PingTimeout, AskVersionAsync, static _ => null, cancellationToken);

    /// <summary>
    /// The answer about a file above the limit.
    /// </summary>
    /// <returns>The result.</returns>
    private static ScanResult TooLarge() => ScanResult.Unavailable("the file is larger than Storage:Antivirus:MaxScanMegabytes");

    /// <summary>
    /// Sends the content in chunks. A daemon that refuses it (its size limit) answers and closes the connection while
    /// the content is still being sent, so a write that fails is no error yet: the answer tells why.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="connection">The connection.</param>
    /// <param name="limit">The most bytes to send.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether all of it was sent, or <see langword="null"/> when it is larger than the limit.</returns>
    private static async Task<bool?> SendAsync(Stream content, Stream connection, long limit, CancellationToken cancellationToken)
    {
        if (!await TryWriteAsync(connection, ScanCommand, cancellationToken))
        {
            return false;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(PrefixLength + ChunkLength);
        try
        {
            var sent = 0L;
            int read;
            while ((read = await content.ReadAsync(buffer.AsMemory(PrefixLength, ChunkLength), cancellationToken)) > 0)
            {
                sent += read;
                if (sent > limit)
                {
                    return null;
                }

                BinaryPrimitives.WriteInt32BigEndian(buffer, read);
                if (!await TryWriteAsync(connection, buffer.AsMemory(0, PrefixLength + read), cancellationToken))
                {
                    return false;
                }
            }
        }
        finally
        {
            // The buffer held a person's file.
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }

        return await TryWriteAsync(connection, EndOfContent, cancellationToken);
    }

    /// <summary>
    /// Writes to the daemon.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="bytes">The bytes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the connection took them.</returns>
    private static async Task<bool> TryWriteAsync(Stream connection, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        try
        {
            await connection.WriteAsync(bytes, cancellationToken);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads one answer, up to the NUL that ends it.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer without its NUL, or <see langword="null"/> when it is cut off or too long.</returns>
    private static async Task<string?> ReadReplyAsync(Stream connection, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxReplyLength];
        var length = 0;
        int read;
        while (length < buffer.Length && (read = await connection.ReadAsync(buffer.AsMemory(length), cancellationToken)) > 0)
        {
            var end = Array.IndexOf(buffer, (byte)0, length, read);
            if (end >= 0)
            {
                return Encoding.Latin1.GetString(buffer, 0, end);
            }

            length += read;
        }

        return null;
    }

    /// <summary>
    /// What an answer says of a file.
    /// </summary>
    /// <param name="reply">The answer.</param>
    /// <param name="complete">Whether the whole file was sent.</param>
    /// <returns>The result.</returns>
    private static ScanResult Interpret(string? reply, bool complete)
    {
        if (reply is null)
        {
            return ScanResult.Unavailable("the answer was cut off or too long");
        }

        if (reply.Length > ReplyStart.Length + FoundEnd.Length && reply.StartsWith(ReplyStart, StringComparison.Ordinal) && reply.EndsWith(FoundEnd, StringComparison.Ordinal))
        {
            var found = Printable(reply[ReplyStart.Length..^FoundEnd.Length]);
            return found.StartsWith(LimitsExceeded, StringComparison.Ordinal) ? ScanResult.TooComplex(found) : ScanResult.Infected(found);
        }

        if (complete && string.Equals(reply, ReplyStart + "OK", StringComparison.Ordinal))
        {
            return ScanResult.Clean;
        }

        return ScanResult.Unavailable(reply.StartsWith("INSTREAM size limit exceeded", StringComparison.Ordinal)
            ? "the file is larger than the StreamMaxLength of clamd"
            : $"clamd answered «{Printable(reply)}»");
    }

    /// <summary>
    /// A text of the daemon that is safe for the log and the audit trail.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Its printable ASCII characters, cut to a short line.</returns>
    private static string Printable(string text)
    {
        var kept = text.Length > MaxSignatureLength ? text[..MaxSignatureLength] : text;
        return string.Create(kept.Length, kept, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = source[i] is >= ' ' and <= '~' ? source[i] : '?';
            }
        });
    }

    /// <summary>
    /// Runs an exchange with the daemon within a time; what goes wrong on the way is an answer, not an exception.
    /// </summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="timeout">The most it may take.</param>
    /// <param name="exchange">The exchange.</param>
    /// <param name="failed">The answer when it failed, by the reason.</param>
    /// <param name="cancellationToken">The cancellation token of the caller.</param>
    /// <returns>The outcome.</returns>
    private async Task<T> BoundedAsync<T>(TimeSpan timeout, Func<CancellationToken, Task<T>> exchange, Func<string, T> failed, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(timeout, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            return await exchange(either.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return failed("clamd did not answer in time");
        }
        catch (SocketException exception)
        {
            return failed($"the connection failed ({exception.SocketErrorCode})");
        }
        catch (IOException)
        {
            return failed("the connection broke off");
        }
    }

    /// <summary>
    /// Opens a connection to the daemon.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection.</returns>
    private async Task<TcpClient> ConnectAsync(CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(ConnectTimeout, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        var client = new TcpClient { NoDelay = true };
        try
        {
            await client.ConnectAsync(_options.Host.Trim(), _options.Port, either.Token);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Has the daemon scan a file.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<ScanResult> ExchangeAsync(Stream content, CancellationToken cancellationToken)
    {
        using var client = await ConnectAsync(cancellationToken);
        await using var connection = client.GetStream();
        if (await SendAsync(content, connection, _options.MaxScanBytes, cancellationToken) is not { } complete)
        {
            return TooLarge();
        }

        return Interpret(await ReadReplyAsync(connection, cancellationToken), complete);
    }

    /// <summary>
    /// Asks the daemon for its version.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The version, or <see langword="null"/> when the answer was cut off.</returns>
    private async Task<ScannerVersion?> AskVersionAsync(CancellationToken cancellationToken)
    {
        using var client = await ConnectAsync(cancellationToken);
        await using var connection = client.GetStream();
        return await TryWriteAsync(connection, VersionCommand, cancellationToken) && await ReadReplyAsync(connection, cancellationToken) is { } reply
            ? ScannerVersion.Parse(Printable(reply))
            : null;
    }

    /// <summary>
    /// Asks the daemon whether it answers.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    private async Task<bool> PingAsync(CancellationToken cancellationToken)
    {
        using var client = await ConnectAsync(cancellationToken);
        await using var connection = client.GetStream();
        return await TryWriteAsync(connection, PingCommand, cancellationToken)
            && string.Equals(await ReadReplyAsync(connection, cancellationToken), "PONG", StringComparison.Ordinal);
    }
}
