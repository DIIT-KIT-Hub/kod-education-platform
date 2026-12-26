using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Modules;
using ODC.Web.BackChannel;
using ODC.Web.Realtime;

namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// The cabinet as two processes (<c>Hosting:Role</c>): an authentication server, which alone has the key that signs the
/// tokens, and a web process, which checks them with its public half and has them renewed over the back channel. Both are the
/// real <c>Program</c> on one throwaway database (<see cref="OdcApplication"/> makes the files, the clock and the fakes, and
/// drops the database). A browser reaches both under one address, as through the proxy (<see cref="SplitProxy"/>). There is no
/// worker: nothing that a test needs may wait for the background work, so no e-mail goes out.
/// </summary>
public sealed class SplitCabinet : IAsyncLifetime
{
    /// <summary>
    /// How the browsers of the tests name themselves.
    /// </summary>
    public const string BrowserName = "ODC-Test-Browser/1.0";

    /// <summary>
    /// The address the authentication server sees the web process at: no entry of the audit trail may name it.
    /// </summary>
    public const string WebAddress = "172.30.96.10";

    /// <summary>
    /// The files, the database, the clock and the fakes of both hosts; its own host never starts.
    /// </summary>
    private readonly OdcApplication _application = new();

    /// <summary>
    /// The wire between the two hosts.
    /// </summary>
    private readonly BackChannelLink _link = new();

    /// <summary>
    /// The certificates of the back channel.
    /// </summary>
    private readonly BackChannelCertificates _certificates;

    /// <summary>
    /// The web process.
    /// </summary>
    private WebApplicationFactory<Program>? _web;

    /// <summary>
    /// The authentication server, or <see langword="null"/> while it is down.
    /// </summary>
    private WebApplicationFactory<Program>? _auth;

    /// <summary>
    /// The way of a browser's request to the web process.
    /// </summary>
    private HttpMessageInvoker? _toWeb;

    /// <summary>
    /// The way of a browser's request to the authentication server, or <see langword="null"/> while it is down.
    /// </summary>
    private HttpMessageInvoker? _toAuth;

    /// <summary>
    /// The last remote address handed to a browser.
    /// </summary>
    private int _lastAddress;

    /// <summary>
    /// Initializes a new instance of the <see cref="SplitCabinet"/> class.
    /// </summary>
    public SplitCabinet()
    {
        _certificates = new BackChannelCertificates(_application.Folder);
        Accounts = new Accounts(_application, CreateApiClient);
    }

    /// <summary>
    /// Gets the clock of both hosts.
    /// </summary>
    public TestClock Clock => _application.Clock;

    /// <summary>
    /// Gets the sign-in helpers; their browsers reach both hosts. The accounts are the demo ones: activating an account needs
    /// an e-mail, which only a worker sends.
    /// </summary>
    public Accounts Accounts { get; }

    /// <summary>
    /// Gets the password of the demo accounts.
    /// </summary>
    public string DemoPassword => _application.DemoPassword;

    /// <summary>
    /// Gets the services of the web process.
    /// </summary>
    public IServiceProvider WebServices => (_web ?? throw new InvalidOperationException("The web process did not start.")).Services;

    /// <summary>
    /// Gets the services of the authentication server.
    /// </summary>
    public IServiceProvider AuthServices => (_auth ?? throw new InvalidOperationException("The authentication server is down.")).Services;

    /// <summary>
    /// Gets the wire between the two hosts.
    /// </summary>
    internal BackChannelLink Link => _link;

    /// <summary>
    /// Creates a browser with cookies and a remote address of its own; the proxy sends each of its requests to the right host.
    /// </summary>
    /// <returns>The browser.</returns>
    public ApiClient CreateApiClient() => CreateClient(new SplitProxy(() => _toWeb, () => _toAuth));

    /// <summary>
    /// Creates a client that reaches one of the hosts with every path, as a proxy with a mistake would.
    /// </summary>
    /// <param name="role">The host: <see cref="ProcessRole.Web"/> or <see cref="ProcessRole.Auth"/>.</param>
    /// <returns>The client.</returns>
    public ApiClient CreateMisroutedClient(ProcessRole role)
    {
        Func<HttpMessageInvoker?> target = role == ProcessRole.Auth ? () => _toAuth : () => _toWeb;
        return CreateClient(new SplitProxy(target, target));
    }

    /// <summary>
    /// Runs code against the services of the web process in a scope of its own (to look into the database).
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">The code.</param>
    /// <returns>Its result.</returns>
    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = WebServices.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    /// <summary>
    /// Starts the authentication server (again, after <see cref="StopAuthServerAsync"/>): the same settings, key and database
    /// in a new process.
    /// </summary>
    public void StartAuthServer()
    {
        if (_auth is not null)
        {
            return;
        }

        var auth = Start(AuthSettings());
        _auth = auth;
        _link.Connect(new HttpMessageInvoker(auth.Server.CreateHandler(context =>
        {
            // What the listener of the back channel does for a connection it let in (BackChannelListener).
            context.Connection.ClientCertificate = _certificates.Client;
            context.Connection.RemoteIpAddress = IPAddress.Parse(WebAddress);
            context.Features.Set(new BackChannelConnection());
        })));
        _toAuth = new HttpMessageInvoker(auth.Server.CreateHandler());
    }

    /// <summary>
    /// Stops the authentication server: nobody signs in, and the web process gets no answer over the back channel.
    /// </summary>
    /// <returns>A task that completes when the host is gone.</returns>
    public async Task StopAuthServerAsync()
    {
        _link.Connect(null);
        _toAuth = null;
        if (_auth is { } auth)
        {
            _auth = null;
            await auth.DisposeAsync();
        }
    }

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        if (!_application.HasServer)
        {
            return;
        }

        await _application.PrepareAsync();
        await _certificates.WriteAsync();
        using (var key = ECDsa.Create())
        {
            key.ImportFromPem(await File.ReadAllTextAsync(_application.SigningKeyPath, TestContext.Current.CancellationToken));
            await File.WriteAllTextAsync(PublicKeyPath(), key.ExportSubjectPublicKeyInfoPem(), TestContext.Current.CancellationToken);
        }

        // The order of the stack: the web process waits for the authentication server (deploy/stack/compose.yaml).
        StartAuthServer();
        _web = Start(WebSettings(), services => services.AddHttpClient(AuthServerClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(_link.Handler));
        _toWeb = new HttpMessageInvoker(_web.Server.CreateHandler());
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAuthServerAsync();
        if (_web is not null)
        {
            await _web.DisposeAsync();
        }

        _toWeb?.Dispose();
        _certificates.Dispose();
        await _application.DisposeAsync();
    }

    /// <summary>
    /// What every process of the cabinet is told alike: how many there are — a worker is counted, though none runs here — and
    /// the backplane several of them need.
    /// </summary>
    /// <param name="role">The role of the process.</param>
    /// <returns>The settings.</returns>
    private Dictionary<string, string?> CommonSettings(ProcessRole role) => new(StringComparer.Ordinal)
    {
        [ProcessRoles.SettingKey] = role.ToString(),
        ["Organizations:Servers"] = "1",
        ["Organizations:AuthServers"] = "1",
        ["Organizations:Processes"] = "3",
        ["Organizations:BackupRootShared"] = "true",
        [RealtimeOptions.RedisConnectionStringKey] = "localhost:6379",
        ["AllowedHosts"] = $"localhost;{BackChannelCertificates.ServerName}",
        ["Authentication:Server:CertificateAuthorityPath"] = _certificates.AuthorityPath,

        // One file has one writer.
        ["Logs:FilePath"] = Path.Combine(_application.Folder, "logs", $"odc-{role}-.log"),
    };

    /// <summary>
    /// The settings of the authentication server: the signing key and the listener of the back channel.
    /// </summary>
    /// <returns>The settings.</returns>
    private Dictionary<string, string?> AuthSettings() => new(CommonSettings(ProcessRole.Auth), StringComparer.Ordinal)
    {
        ["Authentication:Server:Listen"] = "127.0.0.1:8444",
        ["Authentication:Server:CertificatePath"] = _certificates.ServerPath,
        ["Authentication:Server:CertificateKeyPath"] = _certificates.ServerKeyPath,
        ["Authentication:Server:AllowedClients:0"] = BackChannelCertificates.ClientName,
    };

    /// <summary>
    /// The settings of the web process: the public half of the signing key alone, and where the tokens are renewed.
    /// </summary>
    /// <returns>The settings.</returns>
    private Dictionary<string, string?> WebSettings() => new(CommonSettings(ProcessRole.Web), StringComparer.Ordinal)
    {
        ["Authentication:Jwt:SigningKeyPath"] = string.Empty,
        ["Authentication:Jwt:VerificationKeyPaths:0"] = PublicKeyPath(),
        ["Authentication:Server:Url"] = $"https://{BackChannelCertificates.ServerName}:8444",
        ["Authentication:Server:CertificatePath"] = _certificates.ClientPath,
        ["Authentication:Server:CertificateKeyPath"] = _certificates.ClientKeyPath,
    };

    /// <summary>
    /// The file of the public half of the signing key.
    /// </summary>
    /// <returns>The path.</returns>
    private string PublicKeyPath() => Path.Combine(_application.Folder, "jwt-public.pem");

    /// <summary>
    /// Starts a host on the database, the clock and the fakes of the application.
    /// </summary>
    /// <param name="settings">Its settings, over those of the application.</param>
    /// <param name="configure">Replaces services of it.</param>
    /// <returns>The started host.</returns>
    private WebApplicationFactory<Program> Start(Dictionary<string, string?> settings, Action<IServiceCollection>? configure = null)
    {
        var host = _application.WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services =>
            {
                // The backplane must be configured, but no Redis is asked: each host keeps its live messages.
                services.AddSingleton(typeof(HubLifetimeManager<>), typeof(DefaultHubLifetimeManager<>));
                services.AddSingleton<IBackplaneConnection, ConnectedBackplane>();
                configure?.Invoke(services);
            });
        });

        // Starting the server runs the migrations and the seeding, as the real start does.
        _ = host.Server;
        return host;
    }

    /// <summary>
    /// Creates a client with cookies and a remote address of its own.
    /// </summary>
    /// <param name="proxy">Where its requests go.</param>
    /// <returns>The client.</returns>
    private ApiClient CreateClient(SplitProxy proxy)
    {
        _application.RequireServer();
        var cookies = new CookieContainer();
        var http = new HttpClient(new CookieContainerHandler(cookies) { InnerHandler = proxy }) { BaseAddress = new Uri("https://localhost") };
        var number = Interlocked.Increment(ref _lastAddress);
        var address = $"10.{(number >> 16) & 255}.{(number >> 8) & 255}.{number & 255}";
        http.DefaultRequestHeaders.Add(ClientAddressStartupFilter.HeaderName, address);
        http.DefaultRequestHeaders.UserAgent.ParseAdd(BrowserName);
        return new ApiClient(http, cookies, address);
    }
}
