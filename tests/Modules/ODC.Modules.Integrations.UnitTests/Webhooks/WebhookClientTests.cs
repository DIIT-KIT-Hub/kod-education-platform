using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Options;
using ODC.Modules.Integrations.Webhooks.Services;

namespace ODC.Modules.Integrations.UnitTests.Webhooks;

/// <summary>
/// What a failed attempt is called: a system that could not be reached is a failed connection however long the attempt took,
/// and only one that was reached and kept silent did not answer in time. No name is looked up here.
/// </summary>
public sealed class WebhookClientTests
{
    /// <summary>
    /// The host of the webhook.
    /// </summary>
    private const string HostName = "hooks.example.com";

    /// <summary>
    /// The clock of the deadline.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_name_that_does_not_resolve_is_a_failed_connection()
    {
        using var handler = WebhookConnection.CreateHandler(static (_, _) => ValueTask.FromException<Stream>(new SocketException((int)SocketError.HostNotFound)));

        Assert.Equal(new WebhookOutcome(null, WebhookFailure.Connection), await AttemptAsync(handler));
    }

    [Fact]
    public async Task A_connection_not_ready_by_the_deadline_is_a_failed_connection()
    {
        // A name server that keeps silent, or a host that drops the packets.
        var begun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = WebhookConnection.CreateHandler(async (_, cancellationToken) =>
        {
            begun.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return Stream.Null;
        });

        var attempt = AttemptAsync(handler);
        await begun.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
        _time.Advance(WebhookClient.Timeout);

        Assert.Equal(new WebhookOutcome(null, WebhookFailure.Connection), await attempt);
    }

    [Fact]
    public async Task A_system_that_took_the_request_and_keeps_silent_did_not_answer_in_time()
    {
        using var certificate = CreateCertificate();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = (IPEndPoint)listener.LocalEndpoint;
        using var handler = WebhookConnection.CreateHandler(async (_, cancellationToken) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            await socket.ConnectAsync(server, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        });
        handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        handler.SslOptions.CertificateChainPolicy.CustomTrustStore.Add(certificate);

        var attempt = AttemptAsync(handler);
        using var accepted = await listener.AcceptTcpClientAsync(Token);
        await using var stream = new SslStream(accepted.GetStream());
        await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, Token);
        Assert.True(await stream.ReadAsync(new byte[1], Token) > 0);
        _time.Advance(WebhookClient.Timeout);

        Assert.Equal(new WebhookOutcome(null, WebhookFailure.Timeout), await attempt);
    }

    [Fact]
    public async Task An_answer_whose_body_is_cut_off_still_counts_by_its_status()
    {
        // Review R10-E03: the system took the event, and the cabinet sent it nine times more and switched the webhook off.
        using var certificate = CreateCertificate();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = (IPEndPoint)listener.LocalEndpoint;
        using var handler = WebhookConnection.CreateHandler(async (_, cancellationToken) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            await socket.ConnectAsync(server, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        });
        handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        handler.SslOptions.CertificateChainPolicy.CustomTrustStore.Add(certificate);

        var attempt = AttemptAsync(handler);
        using var accepted = await listener.AcceptTcpClientAsync(Token);
        await using var stream = new SslStream(accepted.GetStream());
        await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, Token);
        Assert.True(await stream.ReadAsync(new byte[4096], Token) > 0);
        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 10\r\n\r\nok"), Token);
        await stream.FlushAsync(Token);
        await stream.ShutdownAsync();

        Assert.Equal(new WebhookOutcome(200, null), await attempt);
    }

    /// <summary>
    /// Creates the certificate of the host.
    /// </summary>
    /// <returns>The certificate with its key.</returns>
    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={HostName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(HostName);
        request.CertificateExtensions.Add(names.Build());
        using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        // Windows serves TLS only with a key it imported itself.
        return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), password: null);
    }

    /// <summary>
    /// Makes one attempt of a delivery.
    /// </summary>
    /// <param name="handler">The handler of the webhooks' client.</param>
    /// <returns>What became of it.</returns>
    private Task<WebhookOutcome> AttemptAsync(HttpMessageHandler handler)
    {
        var client = new WebhookClient(new Clients(handler), Options.Create(new WebhookOptions()), _time);
        var delivery = new WebhookDelivery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), WebhookEvents.Signed, "{}", _time.GetUtcNow());
        return client.SendAsync($"https://{HostName}/odc", "secret", delivery, Token);
    }

    /// <summary>
    /// Makes clients over one handler, without a deadline of their own.
    /// </summary>
    /// <param name="handler">The handler.</param>
    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    }
}
