using System.Collections.Concurrent;
using System.Formats.Asn1;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Identity.Auth.Ldap.Services;

namespace ODC.Modules.Identity.UnitTests.Support;

/// <summary>
/// A directory on the loopback that speaks LDAP over TLS (at once or after StartTLS) with a certificate of its own, so the
/// real client of the cabinet talks to it. What it answers is up to the test, hostile answers too.
/// </summary>
internal sealed class LdapTestServer : IAsyncDisposable
{
    /// <summary>The name in its certificate.</summary>
    public const string Host = "dc1.company.example";

    /// <summary>
    /// The listener.
    /// </summary>
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>
    /// The certificate with its key.
    /// </summary>
    private readonly X509Certificate2 _certificate = CreateCertificate();

    /// <summary>
    /// The end of the test.
    /// </summary>
    private readonly CancellationTokenSource _stop = new();

    /// <summary>
    /// The names and passwords received.
    /// </summary>
    private readonly ConcurrentQueue<(string Name, string Password)> _binds = new();

    /// <summary>
    /// The work of accepting.
    /// </summary>
    private readonly Task _accepting;

    /// <summary>
    /// The connections accepted.
    /// </summary>
    private int _connections;

    /// <summary>
    /// Initializes a new instance of the <see cref="LdapTestServer"/> class.
    /// </summary>
    /// <param name="usesStartTls">Whether TLS begins after a plain request.</param>
    public LdapTestServer(bool usesStartTls = false)
    {
        UsesStartTls = usesStartTls;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accepting = AcceptAsync();
    }

    /// <summary>
    /// A result as the writer of enumerated values wants it.
    /// </summary>
    private enum ResultCode
    {
        /// <summary>Success; the other codes are cast.</summary>
        Success = 0,
    }

    /// <summary>Gets the port.</summary>
    public int Port { get; }

    /// <summary>Gets a value indicating whether TLS begins after a plain request.</summary>
    public bool UsesStartTls { get; }

    /// <summary>Gets the certificate as PEM.</summary>
    public string CertificatePem => _certificate.ExportCertificatePem();

    /// <summary>Gets the number of connections accepted.</summary>
    public int Connections => Volatile.Read(ref _connections);

    /// <summary>Gets the names and passwords received.</summary>
    public IReadOnlyList<(string Name, string Password)> Binds => [.. _binds];

    /// <summary>Gets or sets the result of StartTLS.</summary>
    public int StartTlsCode { get; set; }

    /// <summary>Gets or sets the result of a bind.</summary>
    public int BindCode { get; set; }

    /// <summary>Gets or sets the messages that answer a search, by its number (null: nothing is answered).</summary>
    public Func<int, IReadOnlyList<byte[]>>? OnSearch { get; set; } = static id => [Result(id, LdapWire.SearchDone, 0)];

    /// <summary>
    /// Writes an answer with a result.
    /// </summary>
    /// <param name="id">The request it answers.</param>
    /// <param name="operation">Its kind.</param>
    /// <param name="code">The result.</param>
    /// <returns>The message.</returns>
    public static byte[] Result(int id, int operation, int code) => Message(id, operation, writer =>
    {
        writer.WriteEnumeratedValue((ResultCode)code);
        writer.WriteOctetString([]);
        writer.WriteOctetString("a message of the directory"u8);
    });

    /// <summary>
    /// Writes a found entry.
    /// </summary>
    /// <param name="id">The search it answers.</param>
    /// <param name="dn">The name of the entry.</param>
    /// <param name="attributes">The attributes with one value each.</param>
    /// <returns>The message.</returns>
    public static byte[] Entry(int id, string dn, params (string Name, byte[] Value)[] attributes) => Message(id, LdapWire.SearchEntry, writer =>
    {
        writer.WriteOctetString(Encoding.UTF8.GetBytes(dn));
        using (writer.PushSequence())
        {
            foreach (var (name, value) in attributes)
            {
                using (writer.PushSequence())
                {
                    writer.WriteOctetString(Encoding.UTF8.GetBytes(name));
                    using (writer.PushSetOf())
                    {
                        writer.WriteOctetString(value);
                    }
                }
            }
        }
    });

    /// <summary>
    /// Writes a reference to another server.
    /// </summary>
    /// <param name="id">The search it answers.</param>
    /// <param name="address">The other server.</param>
    /// <returns>The message.</returns>
    public static byte[] Reference(int id, string address)
        => Message(id, LdapWire.SearchReference, writer => writer.WriteOctetString(Encoding.UTF8.GetBytes(address)));

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _accepting;
        _certificate.Dispose();
        _stop.Dispose();
    }

    /// <summary>
    /// Writes a message.
    /// </summary>
    /// <param name="id">Its number.</param>
    /// <param name="operation">Its kind.</param>
    /// <param name="content">Writes the content.</param>
    /// <returns>The message.</returns>
    private static byte[] Message(int id, int operation, Action<AsnWriter> content)
    {
        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(id);
            using (writer.PushSequence(new Asn1Tag(TagClass.Application, operation, isConstructed: true)))
            {
                content(writer);
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// Makes a certificate of a TLS server that is its own authority.
    /// </summary>
    /// <returns>The certificate with a key every system's TLS can use.</returns>
    private static X509Certificate2 CreateCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={Host}", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(Host);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));
        var now = TimeProvider.System.GetUtcNow();
        using var made = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), null);
    }

    /// <summary>
    /// Reads one message.
    /// </summary>
    /// <param name="stream">The connection.</param>
    /// <param name="cancellationToken">The end of the test.</param>
    /// <returns>The message.</returns>
    private static async Task<LdapMessage> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        // The requests of the cabinet are far shorter than what two bytes of a length hold.
        var head = new byte[4];
        await stream.ReadExactlyAsync(head.AsMemory(0, 2), cancellationToken);
        var (length, used) = ((int)head[1], 2);
        if (length > 0x7F)
        {
            var size = head[1] & 0x7F;
            await stream.ReadExactlyAsync(head.AsMemory(2, size), cancellationToken);
            length = size == 1 ? head[2] : (head[2] << 8) | head[3];
            used += size;
        }

        var message = new byte[used + length];
        head.AsSpan(0, used).CopyTo(message);
        await stream.ReadExactlyAsync(message.AsMemory(used), cancellationToken);
        return LdapWire.Read(message);
    }

    /// <summary>
    /// Reads the name and the password of a bind.
    /// </summary>
    /// <param name="message">The request.</param>
    /// <returns>The name and the password.</returns>
    private static (string Name, string Password) ReadBind(LdapMessage message)
    {
        var bind = new AsnReader(message.Content, AsnEncodingRules.BER).ReadSequence(new Asn1Tag(TagClass.Application, 0, isConstructed: true));
        _ = bind.ReadInteger();
        var name = Encoding.UTF8.GetString(bind.ReadOctetString());
        return (name, Encoding.UTF8.GetString(bind.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific, 0))));
    }

    /// <summary>
    /// Accepts connections one after another.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                Interlocked.Increment(ref _connections);
                await ServeAsync(client.GetStream());
            }
            catch (Exception exception) when (exception is IOException or SocketException or AuthenticationException or OperationCanceledException or ObjectDisposedException)
            {
                // The cabinet hung up, refused the certificate, or the test is over.
            }
        }
    }

    /// <summary>
    /// Serves one connection until it closes.
    /// </summary>
    /// <param name="plain">The connection.</param>
    /// <returns>A task.</returns>
    private async Task ServeAsync(NetworkStream plain)
    {
        if (UsesStartTls)
        {
            var request = await ReadAsync(plain, _stop.Token);
            await plain.WriteAsync(Result(request.Id, LdapWire.ExtendedResponse, StartTlsCode), _stop.Token);
        }

        await using var stream = new SslStream(plain);
        await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = _certificate }, _stop.Token);
        while (true)
        {
            var message = await ReadAsync(stream, _stop.Token);
            switch (message.Operation)
            {
                case 0:
                    _binds.Enqueue(ReadBind(message));
                    await stream.WriteAsync(Result(message.Id, LdapWire.BindResponse, BindCode), _stop.Token);
                    break;
                case 3:
                    foreach (var answer in OnSearch?.Invoke(message.Id) ?? [])
                    {
                        await stream.WriteAsync(answer, _stop.Token);
                    }

                    break;
                default:
                    return;
            }
        }
    }
}
