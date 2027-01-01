using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ODC.Platform.Infrastructure.Processing;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Security;

namespace ODC.Platform.UnitTests.Infrastructure.Processing;

/// <summary>
/// The cabinet's side of the mutual TLS, over real connections: it speaks only with a server whose certificate the pinned
/// authority issued for that very name, and shows its own certificate.
/// </summary>
public sealed class ProcessingConnectionTests : IDisposable
{
    /// <summary>
    /// The files of the certificates.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The authority the cabinet is given.
    /// </summary>
    private readonly X509Certificate2 _authority = ProcessingFixture.Authority("ODC test authority");

    /// <summary>
    /// An authority with the same name and another key.
    /// </summary>
    private readonly X509Certificate2 _stranger = ProcessingFixture.Authority("ODC test authority");

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        _authority.Dispose();
        _stranger.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task The_cabinet_shows_its_certificate_to_the_right_server()
    {
        await using var server = await StartAsync(_authority, "localhost", PinnedAuthority.ServerUsage);

        // The check waits three seconds at most, which a busy machine may take for the handshake (review R16-11).
        var client = ProcessingFixture.Client(Options(server));
        var isAlive = false;
        for (var attempt = 0; attempt < 10 && !isAlive; attempt++)
        {
            isAlive = await client.IsAliveAsync(Token);
        }

        Assert.True(isAlive);
    }

    [Fact]
    public async Task A_server_of_another_authority_another_name_or_a_client_certificate_gets_nothing()
    {
        await using var ofAnotherAuthority = await StartAsync(_stranger, "localhost", PinnedAuthority.ServerUsage);
        await using var ofAnotherName = await StartAsync(_authority, "processing.example", PinnedAuthority.ServerUsage);
        await using var ofAClient = await StartAsync(_authority, "localhost", PinnedAuthority.ClientUsage);

        Assert.False(await ProcessingFixture.Client(Options(ofAnotherAuthority)).IsAliveAsync(Token));
        Assert.False(await ProcessingFixture.Client(Options(ofAnotherName)).IsAliveAsync(Token));
        Assert.False(await ProcessingFixture.Client(Options(ofAClient)).IsAliveAsync(Token));
    }

    [Fact]
    public async Task A_service_that_is_down_is_unavailable()
    {
        var server = await StartAsync(_authority, "localhost", PinnedAuthority.ServerUsage);
        var client = ProcessingFixture.Client(Options(server));
        await server.DisposeAsync();

        var answer = await client.SendAsync(ProcessingRoutes.Images, new MemoryStream([1]), 1, 100, [], Token);

        Assert.Equal(ProcessingResult.Unavailable, answer.Result);
        Assert.False(await client.IsAliveAsync(Token));
    }

    [Fact]
    public void The_start_refuses_an_address_without_TLS_or_without_the_files()
    {
        var (certificate, key) = ProcessingFixture.Issue(_folder.Path, _authority, "odc-web", PinnedAuthority.ClientUsage);
        var authority = ProcessingFixture.Write(_folder.Path, _authority);
        var settings = new ProcessingSettings();

        Assert.True(settings.Validate(null, new ProcessingOptions()).Succeeded);
        Assert.True(settings.Validate(null, With("https://processing:8443", certificate)).Succeeded);
        Assert.True(settings.Validate(null, With("http://processing:8443", certificate)).Failed);
        Assert.True(settings.Validate(null, With("https://processing:8443/v1", certificate)).Failed);
        Assert.True(settings.Validate(null, With("https://user@processing:8443", certificate)).Failed);
        Assert.True(settings.Validate(null, With("https://processing:8443", string.Empty)).Failed);
        Assert.True(settings.Validate(null, With("https://processing:8443", Path.Combine(_folder.Path, "missing.crt"))).Failed);

        // A certificate that is no authority's cannot be pinned as one.
        Assert.True(settings.Validate(null, new ProcessingOptions { Url = "https://processing:8443", ClientCertificatePath = certificate, ClientCertificateKeyPath = key, CertificateAuthorityPath = certificate }).Failed);

        ProcessingOptions With(string url, string path)
            => new() { Url = url, ClientCertificatePath = path, ClientCertificateKeyPath = key, CertificateAuthorityPath = authority };
    }

    /// <summary>
    /// The settings of a cabinet that calls a server of the test.
    /// </summary>
    /// <param name="server">The server.</param>
    /// <returns>The settings.</returns>
    private ProcessingOptions Options(WebApplication server)
    {
        var address = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        var (certificate, key) = ProcessingFixture.Issue(_folder.Path, _authority, "odc-web", PinnedAuthority.ClientUsage);
        return new ProcessingOptions
        {
            Url = $"https://localhost:{new Uri(address).Port}",
            ClientCertificatePath = certificate,
            ClientCertificateKeyPath = key,
            CertificateAuthorityPath = ProcessingFixture.Write(_folder.Path, _authority),
        };
    }

    /// <summary>
    /// Starts a server that answers only to a certificate named <c>odc-web</c>.
    /// </summary>
    /// <param name="authority">Who issued its certificate.</param>
    /// <param name="name">The name in it.</param>
    /// <param name="usage">What the certificate is for.</param>
    /// <returns>The server.</returns>
    private async Task<WebApplication> StartAsync(X509Certificate2 authority, string name, string usage)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder.Path, Guid.NewGuid().ToString("N"))).FullName;
        var (certificate, key) = ProcessingFixture.Issue(folder, authority, name, usage);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();

        // Through the handshake's callback: Kestrel itself refuses to start with a certificate that is not for servers,
        // and one of these servers presents exactly such a one.
        var server = PemCertificates.LoadWithKey(certificate, key);
        builder.WebHost.UseKestrelHttpsConfiguration().ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen =>
        {
            listen.Protocols = HttpProtocols.Http2;
            listen.UseHttps(new TlsHandshakeCallbackOptions
            {
                OnConnection = _ => ValueTask.FromResult(new SslServerAuthenticationOptions
                {
                    ServerCertificate = server,
                    ClientCertificateRequired = true,
                    RemoteCertificateValidationCallback = static (_, client, _, _) => client is X509Certificate2 presented && PemCertificates.CommonNameOf(presented) == "odc-web",
                }),
            });
        }));
        var app = builder.Build();
        app.MapGet(ProcessingRoutes.Health, static () => Results.Ok());
        await app.StartAsync(Token);
        return app;
    }
}
