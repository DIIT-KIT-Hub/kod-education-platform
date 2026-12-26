using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Processing.Core.Security;
using ODC.Web.BackChannel;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.BackChannel;

/// <summary>
/// The back channel over real connections: who gets past the handshake, what is answered there, and that the addresses of the
/// site stay as they were.
/// </summary>
public sealed class BackChannelListenerTests : IDisposable
{
    /// <summary>
    /// The name of the authentication server's certificate.
    /// </summary>
    private const string ServerName = "localhost";

    /// <summary>
    /// The name of a web process.
    /// </summary>
    private const string ClientName = "odc-web";

    /// <summary>
    /// The files of the certificates.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The authority of the cabinet.
    /// </summary>
    private readonly X509Certificate2 _authority = NewAuthority();

    /// <summary>
    /// An authority with the same name and another key.
    /// </summary>
    private readonly X509Certificate2 _stranger = NewAuthority();

    /// <summary>
    /// The renewals of the server.
    /// </summary>
    private readonly RecordingRenewals _renewals = new();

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
    public async Task A_web_process_has_a_sign_in_renewed_as_its_browser()
    {
        await using var app = await StartAsync();
        using var client = Client(app, _authority, ClientName, PinnedAuthority.ClientUsage);
        var signIn = Guid.CreateVersion7();
        var presented = RefreshToken.Format(RefreshToken.NewKey(), signIn, 1);

        var outcome = await new RemoteSignInRenewals(client.Server).RenewAsync(presented, null, new SignInClient("203.0.113.7", "Browser/1.0"), Token);

        Assert.Equal(RefreshStatus.Reused, outcome.Result.Status);
        Assert.Equal((presented, null, new SignInClient("203.0.113.7", "Browser/1.0")), Assert.Single(_renewals.Asked));

        // Whoever else asks about the client of the request sees the browser too, never the web process.
        Assert.Equal(("203.0.113.7", "Browser/1.0"), Assert.Single(_renewals.Seen));
    }

    [Fact]
    public async Task The_server_tells_which_key_signs()
    {
        await using var app = await StartAsync();
        using var client = Client(app, _authority, ClientName, PinnedAuthority.ClientUsage);

        var health = await client.Server.FindHealthAsync(Token);

        Assert.Equal(new BackChannelHealth(true, app.Services.GetRequiredService<JwtSigningKey>().SecurityKey.KeyId), health);
    }

    [Fact]
    public async Task Nobody_else_gets_past_the_handshake()
    {
        await using var app = await StartAsync();
        using var ofAnotherAuthority = Client(app, _stranger, ClientName, PinnedAuthority.ClientUsage);
        using var ofAnotherName = Client(app, _authority, "odc-worker", PinnedAuthority.ClientUsage);
        using var ofAServer = Client(app, _authority, ClientName, PinnedAuthority.ServerUsage);

        Assert.Null(await ofAnotherAuthority.Server.FindHealthAsync(Token));
        Assert.Null(await ofAnotherName.Server.FindHealthAsync(Token));
        Assert.Null(await ofAServer.Server.FindHealthAsync(Token));
    }

    [Fact]
    public async Task The_site_and_the_back_channel_do_not_reach_each_other()
    {
        await using var app = await StartAsync();
        using var client = Client(app, _authority, ClientName, PinnedAuthority.ClientUsage);
        using var site = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }) { BaseAddress = Address(app, Uri.UriSchemeHttp) };

        // The site answers as before at its own address, without a redirect to the port of the back channel.
        using var page = await site.GetAsync(new Uri("/page", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        using var health = await site.GetAsync(new Uri(BackChannelRoutes.Health, UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.NotFound, health.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, await client.StatusAsync(HttpMethod.Get, "/page", null, Token));
        Assert.Equal(HttpStatusCode.NotFound, await client.StatusAsync(HttpMethod.Get, BackChannelRoutes.Renewals, null, Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"refreshToken\":null,\"clientAddress\":null,\"userAgent\":null}")]
    public async Task A_request_that_is_none_renews_nothing(string body)
    {
        await using var app = await StartAsync();
        using var client = Client(app, _authority, ClientName, PinnedAuthority.ClientUsage);

        Assert.Equal(HttpStatusCode.BadRequest, await client.StatusAsync(HttpMethod.Post, BackChannelRoutes.Renewals, body, Token));
        Assert.Empty(_renewals.Asked);
    }

    [Fact]
    public async Task A_failure_is_no_answer_and_says_nothing_more()
    {
        _renewals.Fails = true;
        await using var app = await StartAsync();
        using var client = Client(app, _authority, ClientName, PinnedAuthority.ClientUsage);
        var presented = RefreshToken.Format(RefreshToken.NewKey(), Guid.CreateVersion7(), 1);

        await Assert.ThrowsAsync<SignInUnavailableException>(() => new RemoteSignInRenewals(client.Server).RenewAsync(presented, null, new SignInClient(null, null), Token));
        Assert.Single(_renewals.Asked);
    }

    [Theory]
    [InlineData("All")]
    [InlineData("Web")]
    [InlineData("Worker")]
    public void Another_role_keeps_its_addresses_and_opens_nothing(string role)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Hosting:Role"] = role, ["urls"] = "http://127.0.0.1:0" });
        var registered = builder.Services.Count;

        builder.AddBackChannelListener();

        Assert.Equal(registered, builder.Services.Count);
        Assert.Equal("http://127.0.0.1:0", builder.Configuration["urls"]);
    }

    [Theory]
    [InlineData("http://127.0.0.1:5000/path")]
    [InlineData("ftp://127.0.0.1:5000")]
    [InlineData("127.0.0.1:5000")]
    public void An_address_that_cannot_be_opened_stops_the_start(string address)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Hosting:Role"] = "Auth", ["urls"] = address });

        var exception = Assert.Throws<InvalidOperationException>(() => builder.AddBackChannelListener());

        Assert.Contains(address, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Finds an address the server listens at.
    /// </summary>
    /// <param name="app">The server.</param>
    /// <param name="scheme">Its scheme.</param>
    /// <returns>The address.</returns>
    private static Uri Address(WebApplication app, string scheme)
        => app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Select(static a => new Uri(a)).Single(a => a.Scheme == scheme);

    /// <summary>
    /// Makes an authority.
    /// </summary>
    /// <returns>The certificate with its key.</returns>
    private static X509Certificate2 NewAuthority()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=ODC test authority", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    /// <summary>
    /// Starts an authentication server with a site of one page and the back channel, each at a free port.
    /// </summary>
    /// <returns>The server.</returns>
    private async Task<WebApplication> StartAsync()
    {
        var (certificate, key) = Issue(_authority, ServerName, PinnedAuthority.ServerUsage);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Hosting:Role"] = "Auth",
            ["urls"] = "http://127.0.0.1:0",
            ["https_port"] = null,
            ["AllowedHosts"] = "*",
            ["Authentication:Server:Listen"] = "127.0.0.1:0",
            ["Authentication:Server:CertificatePath"] = certificate,
            ["Authentication:Server:CertificateKeyPath"] = key,
            ["Authentication:Server:CertificateAuthorityPath"] = Write(_authority),
            ["Authentication:Server:AllowedClients:0"] = ClientName,
        });

        // Without the check of the settings, which refuses a port of the system's choice.
        builder.Services.Configure<AuthServerOptions>(builder.Configuration.GetSection(AuthServerOptions.SectionName));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<LogThrottle>();
        builder.Services.AddSingleton<ISignInRenewals>(_renewals);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(_ => new JwtSigningKey(Options.Create(new JwtOptions()), _folder.Environment, new EphemeralDataProtectionProvider(), NullLogger<JwtSigningKey>.Instance));
        builder.Services.AddSingleton<JwtKeyHealthCheck>();
        builder.AddBackChannelListener();

        var app = builder.Build();
        _renewals.Context = app.Services.GetRequiredService<IHttpContextAccessor>();
        app.UseBackChannel();
        app.UseHttpsRedirection();
        app.MapGet("/page", static () => "page");
        await app.StartAsync(Token);
        return app;
    }

    /// <summary>
    /// Makes the client of a web process, connecting as in production.
    /// </summary>
    /// <param name="app">The server.</param>
    /// <param name="authority">Who issued the client's certificate.</param>
    /// <param name="name">The name in it.</param>
    /// <param name="usage">What it is for.</param>
    /// <returns>The client.</returns>
    private WebProcess Client(WebApplication app, X509Certificate2 authority, string name, string usage)
    {
        var port = Address(app, Uri.UriSchemeHttps).Port;
        var (certificate, key) = Issue(authority, name, usage);
        return new WebProcess(port, new AuthServerOptions
        {
            Url = $"https://{ServerName}:{port}",
            CertificatePath = certificate,
            CertificateKeyPath = key,
            CertificateAuthorityPath = Write(_authority),
        });
    }

    /// <summary>
    /// Issues a certificate and writes it with its key into two PEM files.
    /// </summary>
    /// <param name="authority">Who issues it.</param>
    /// <param name="name">Its common name, and the server's DNS name.</param>
    /// <param name="usage">What it is for.</param>
    /// <returns>The paths.</returns>
    private (string Certificate, string Key) Issue(X509Certificate2 authority, string name, string usage)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.Create(authority, DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(7), RandomNumberGenerator.GetBytes(16));
        var file = Path.Combine(_folder.Path, Guid.NewGuid().ToString("N"));
        File.WriteAllText($"{file}.crt", certificate.ExportCertificatePem());
        File.WriteAllText($"{file}.key", key.ExportPkcs8PrivateKeyPem());
        return ($"{file}.crt", $"{file}.key");
    }

    /// <summary>
    /// Writes an authority's certificate, without its key.
    /// </summary>
    /// <param name="authority">The authority.</param>
    /// <returns>The path.</returns>
    private string Write(X509Certificate2 authority)
    {
        var path = Path.Combine(_folder.Path, $"{Guid.NewGuid():N}.crt");
        File.WriteAllText(path, authority.ExportCertificatePem());
        return path;
    }

    /// <summary>
    /// Renewals that remember what they were asked and end every sign-in.
    /// </summary>
    private sealed class RecordingRenewals : ISignInRenewals
    {
        /// <summary>
        /// Gets what was asked.
        /// </summary>
        public List<(string Token, int? Proven, SignInClient Client)> Asked { get; } = [];

        /// <summary>
        /// Gets the client each request itself named then.
        /// </summary>
        public List<(string? Address, string UserAgent)> Seen { get; } = [];

        /// <summary>
        /// Gets or sets the way to the request under way.
        /// </summary>
        public IHttpContextAccessor? Context { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether every renewal fails.
        /// </summary>
        public bool Fails { get; set; }

        /// <inheritdoc />
        public Task<RenewalOutcome> RenewAsync(string refreshToken, int? provenGeneration, SignInClient client, CancellationToken cancellationToken)
        {
            var context = Context!.HttpContext!;
            Asked.Add((refreshToken, provenGeneration, client));
            Seen.Add((context.Connection.RemoteIpAddress?.ToString(), context.Request.Headers.UserAgent.ToString()));
            return Fails
                ? throw new InvalidOperationException("The database is away.")
                : Task.FromResult(new RenewalOutcome(new RefreshResult(RefreshStatus.Reused, Guid.CreateVersion7()), null));
        }
    }

    /// <summary>
    /// A web process: the client of the cabinet over the production's handler, which connects to the loopback alone.
    /// </summary>
    private sealed class WebProcess : IHttpClientFactory, IDisposable
    {
        /// <summary>
        /// The connections.
        /// </summary>
        private readonly SocketsHttpHandler _handler;

        /// <summary>
        /// The address of the server.
        /// </summary>
        private readonly Uri _address;

        /// <summary>
        /// Initializes a new instance of the <see cref="WebProcess"/> class.
        /// </summary>
        /// <param name="port">The port of the back channel.</param>
        /// <param name="options">The settings.</param>
        public WebProcess(int port, AuthServerOptions options)
        {
            _address = new Uri(options.Url);
            _handler = AuthServerHandler.Create(options);
            _handler.ConnectCallback = async (_, cancellationToken) =>
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            };
            Server = new AuthServerClient(this, Options.Create(options), new LogThrottle(TimeProvider.System), TimeProvider.System, NullLogger<AuthServerClient>.Instance);
        }

        /// <summary>
        /// Gets the client.
        /// </summary>
        public AuthServerClient Server { get; }

        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);

        /// <summary>
        /// Sends a request of any kind.
        /// </summary>
        /// <param name="method">The method.</param>
        /// <param name="path">The address.</param>
        /// <param name="body">The body, if any.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The status of the answer.</returns>
        public async Task<HttpStatusCode> StatusAsync(HttpMethod method, string path, string? body, CancellationToken cancellationToken)
        {
            using var client = CreateClient(string.Empty);
            using var request = new HttpRequestMessage(method, new Uri(_address, path))
            {
                Version = HttpVersion.Version20,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact,
                Content = body is null ? null : new StringContent(body),
            };
            using var response = await client.SendAsync(request, cancellationToken);
            return response.StatusCode;
        }

        /// <inheritdoc />
        public void Dispose() => _handler.Dispose();
    }
}
