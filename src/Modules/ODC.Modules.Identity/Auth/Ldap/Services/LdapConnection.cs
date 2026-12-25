using System.Buffers.Binary;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using ODC.Modules.Identity.Auth.Ldap.Domain;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// One encrypted connection to a directory. Nothing but the request to turn TLS on is ever sent before the certificate was
/// checked, and a message is read to its last byte and no further, so nothing sent before TLS counts after it.
/// </summary>
internal sealed class LdapConnection : IAsyncDisposable
{
    /// <summary>
    /// The longest answer that is read.
    /// </summary>
    private const int MaxMessage = 256 * 1024;

    /// <summary>
    /// The most answers read for one search: the entries, the references an Active Directory adds, the end.
    /// </summary>
    private const int MaxAnswers = 100;

    /// <summary>
    /// The encrypted stream.
    /// </summary>
    private readonly SslStream _stream;

    /// <summary>
    /// The number of the last message.
    /// </summary>
    private int _id;

    /// <summary>
    /// Initializes a new instance of the <see cref="LdapConnection"/> class.
    /// </summary>
    /// <param name="stream">The encrypted stream.</param>
    /// <param name="id">The number of the last message sent.</param>
    private LdapConnection(SslStream stream, int id)
    {
        _stream = stream;
        _id = id;
    }

    /// <summary>
    /// Connects and turns TLS on.
    /// </summary>
    /// <param name="server">The directory.</param>
    /// <param name="address">Where it listens: its name and port.</param>
    /// <param name="tls">The rules of TLS.</param>
    /// <param name="cancellationToken">Ends the attempt.</param>
    /// <returns>The connection.</returns>
    public static async Task<LdapConnection> OpenAsync(LdapServer server, (string Host, int Port) address, SslClientAuthenticationOptions tls, CancellationToken cancellationToken)
    {
        Stream open = await ConnectAsync(address, cancellationToken);
        SslStream? encrypted = null;
        try
        {
            var id = 0;
            if (server.UsesStartTls)
            {
                id = 1;
                await open.WriteAsync(LdapWire.StartTls(id), cancellationToken);
                var answer = await ReadAsync(open, cancellationToken);
                if (answer.Id != id || answer.Operation != LdapWire.ExtendedResponse || LdapWire.ReadResult(answer) != 0)
                {
                    throw new InvalidDataException("The directory did not turn TLS on.");
                }
            }

            encrypted = new SslStream(open, leaveInnerStreamOpen: false);
            await encrypted.AuthenticateAsClientAsync(tls, cancellationToken);
            return new LdapConnection(encrypted, id);
        }
        catch
        {
            await (encrypted ?? open).DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Signs in.
    /// </summary>
    /// <param name="account">The name and the password, neither empty: a bind without a password "succeeds" and proves nothing
    /// (RFC 4513 §5.1.2).</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The result code.</returns>
    public async Task<int> BindAsync(LdapAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (account.Name.Length == 0 || account.Password.Length == 0)
        {
            throw new ArgumentException("A bind needs a name and a password.", nameof(account));
        }

        var password = Encoding.UTF8.GetBytes(account.Password);
        var message = LdapWire.Bind(++_id, account.Name, password);
        try
        {
            await _stream.WriteAsync(message, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
            CryptographicOperations.ZeroMemory(message);
        }

        var answer = await NextAsync(cancellationToken);
        return answer.Operation == LdapWire.BindResponse ? LdapWire.ReadResult(answer) : throw Unexpected();
    }

    /// <summary>
    /// Searches.
    /// </summary>
    /// <param name="query">The search.</param>
    /// <param name="timeLimit">The seconds the directory may take.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The result code and the people found.</returns>
    public async Task<(int Code, List<LdapEntry> Entries)> SearchAsync(LdapQuery query, int timeLimit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await _stream.WriteAsync(LdapWire.Search(++_id, query, timeLimit), cancellationToken);
        var entries = new List<LdapEntry>();
        for (var i = 0; i < MaxAnswers; i++)
        {
            var answer = await NextAsync(cancellationToken);
            switch (answer.Operation)
            {
                case LdapWire.SearchEntry when entries.Count < LdapWire.MaxEntries:
                    entries.Add(LdapWire.ReadEntry(answer, query.MailAttribute));
                    break;
                case LdapWire.SearchEntry or LdapWire.SearchReference:
                    break;
                case LdapWire.SearchDone:
                    return (LdapWire.ReadResult(answer), entries);
                default:
                    throw Unexpected();
            }
        }

        throw new InvalidDataException("The directory answered too much.");
    }

    /// <summary>
    /// Says goodbye; a directory that is gone already changes nothing.
    /// </summary>
    /// <param name="cancellationToken">Ends the attempt.</param>
    /// <returns>A task.</returns>
    public async Task CloseAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _stream.WriteAsync(LdapWire.Unbind(++_id), cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            // The answer is known already.
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _stream.DisposeAsync();

    /// <summary>
    /// The failure of an answer that answers something else.
    /// </summary>
    /// <returns>The exception.</returns>
    private static InvalidDataException Unexpected() => new("The directory answered something else.");

    /// <summary>
    /// Connects.
    /// </summary>
    /// <param name="address">The name and the port.</param>
    /// <param name="cancellationToken">Ends the attempt.</param>
    /// <returns>The stream, not encrypted yet.</returns>
    private static async Task<NetworkStream> ConnectAsync((string Host, int Port) address, CancellationToken cancellationToken)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(address.Host, address.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Reads one message, its length first.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The message.</returns>
    private static async Task<LdapMessage> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var head = new byte[6];
        await stream.ReadExactlyAsync(head.AsMemory(0, 2), cancellationToken);
        var (length, used) = ((uint)head[1], 2);
        if (length > 0x7F)
        {
            // The long form: how many bytes hold the length. Active Directory always writes four.
            var size = head[1] & 0x7F;
            if (size is 0 or > 4)
            {
                throw new InvalidDataException("The directory answered with an unreadable length.");
            }

            await stream.ReadExactlyAsync(head.AsMemory(2, size), cancellationToken);
            var bytes = new byte[4];
            head.AsSpan(2, size).CopyTo(bytes.AsSpan(4 - size));
            (length, used) = (BinaryPrimitives.ReadUInt32BigEndian(bytes), 2 + size);
        }

        if (length > MaxMessage)
        {
            throw new InvalidDataException("The directory answered with too long a message.");
        }

        var message = new byte[used + (int)length];
        head.AsSpan(0, used).CopyTo(message);
        await stream.ReadExactlyAsync(message.AsMemory(used), cancellationToken);
        return LdapWire.Read(message);
    }

    /// <summary>
    /// Reads the next answer to the last request.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The answer.</returns>
    private async Task<LdapMessage> NextAsync(CancellationToken cancellationToken)
    {
        // The number 0 is the directory's notice that it hangs up: no answer to anything.
        var answer = await ReadAsync(_stream, cancellationToken);
        return answer.Id == _id ? answer : throw Unexpected();
    }
}
