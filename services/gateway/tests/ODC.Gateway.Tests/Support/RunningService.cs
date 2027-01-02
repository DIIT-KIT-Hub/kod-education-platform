using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using ODC.Gateway.Hosting;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Security;

namespace ODC.Gateway.Tests.Support;

/// <summary>
/// The real gateway on a free port of this machine, with an authority of its own and a Telegram that is a function.
/// </summary>
internal sealed class RunningService : IAsyncDisposable
{
    /// <summary>
    /// The token of a bot that does not exist.
    /// </summary>
    public const string Token = "123456:not-a-real-token-of-any-bot";

    /// <summary>
    /// The files of the gateway.
    /// </summary>
    private readonly string _folder;

    /// <summary>
    /// The gateway.
    /// </summary>
    private readonly WebApplication _app;

    /// <summary>
    /// Whether it was stopped already.
    /// </summary>
    private bool _isStopped;

    /// <summary>
    /// Initializes a new instance of the <see cref="RunningService"/> class.
    /// </summary>
    /// <param name="folder">Its files.</param>
    /// <param name="authority">Its authority.</param>
    /// <param name="telegram">Its Telegram.</param>
    /// <param name="app">The gateway, started.</param>
    private RunningService(string folder, X509Certificate2 authority, StubTelegram telegram, WebApplication app)
    {
        _folder = folder;
        _app = app;
        Authority = authority;
        Telegram = telegram;
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        Port = new Uri(address).Port;
    }

    /// <summary>
    /// Gets the authority of the gateway and its clients.
    /// </summary>
    public X509Certificate2 Authority { get; }

    /// <summary>
    /// Gets what stands in for Telegram.
    /// </summary>
    public StubTelegram Telegram { get; }

    /// <summary>
    /// Gets the port.
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// Gets the folder of the log.
    /// </summary>
    public string LogFolder => Path.Combine(_folder, "logs");

    /// <summary>
    /// Starts a gateway.
    /// </summary>
    /// <param name="settings">Settings beside the usual ones, each <c>--Section:Name=value</c>.</param>
    /// <returns>The gateway.</returns>
    public static async Task<RunningService> StartAsync(params string[] settings)
    {
        var folder = Directory.CreateTempSubdirectory("odc-gateway-").FullName;
        var authority = TestCertificates.Authority("ODC test authority");
        var telegram = new StubTelegram();
        var app = GatewayApplication.Build([.. Settings(folder, authority), .. settings], new IPEndPoint(IPAddress.Loopback, 0), telegram);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new RunningService(folder, authority, telegram, app);
    }

    /// <summary>
    /// Writes the files of a gateway and names them.
    /// </summary>
    /// <param name="folder">Where they go.</param>
    /// <param name="authority">Who issues the certificate.</param>
    /// <returns>The arguments of the command line.</returns>
    public static IReadOnlyList<string> Settings(string folder, X509Certificate2 authority)
    {
        var (certificate, key) = TestCertificates.Issue(authority, "CN=localhost", PinnedAuthority.ServerUsage);
        File.WriteAllText(Path.Combine(folder, "service.crt"), certificate);
        File.WriteAllText(Path.Combine(folder, "service.key"), key);
        File.WriteAllText(Path.Combine(folder, "ca.crt"), authority.ExportCertificatePem());
        File.WriteAllText(Path.Combine(folder, "token"), Token + "\n");
        return
        [
            $"--Tls:CertificatePath={Path.Combine(folder, "service.crt")}",
            $"--Tls:KeyPath={Path.Combine(folder, "service.key")}",
            $"--Tls:ClientAuthorityPath={Path.Combine(folder, "ca.crt")}",
            "--Tls:AllowedClients:0=odc-worker",
            "--Tls:AllowedClients:1=odc",
            $"--Telegram:BotTokenPath={Path.Combine(folder, "token")}",
            $"--Logs:FilePath={Path.Combine(folder, "logs", "gateway-.log")}",
        ];
    }

    /// <summary>
    /// The reason an answer names.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <returns>The reason, if there is one.</returns>
    public static string? OutcomeOf(HttpResponseMessage response)
        => response.Headers.TryGetValues(ProcessingHeaders.Outcome, out var values) ? values.Single() : null;

    /// <summary>
    /// Asks the gateway.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="route">The address.</param>
    /// <param name="json">The body.</param>
    /// <returns>The answer.</returns>
    public static async Task<HttpResponseMessage> AskAsync(HttpClient client, string route, string json)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Reads the body of an answer.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <returns>The body.</returns>
    public static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
        => JsonElement.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

    /// <summary>
    /// Makes a client.
    /// </summary>
    /// <param name="certificate">What it shows, as PEM texts; <see langword="null"/>: nothing.</param>
    /// <returns>The client.</returns>
    public HttpClient Client((string Certificate, string Key)? certificate)
    {
        var tls = new SslClientAuthenticationOptions
        {
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            CertificateChainPolicy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, CustomTrustStore = { Authority } },
        };
        if (certificate is { } shown)
        {
            using var parsed = X509Certificate2.CreateFromPem(shown.Certificate, shown.Key);
            var usable = X509CertificateLoader.LoadPkcs12(parsed.Export(X509ContentType.Pfx), password: null);
            tls.ClientCertificateContext = SslStreamCertificateContext.Create(usable, additionalCertificates: null, offline: true);
        }

        return new HttpClient(new SocketsHttpHandler { SslOptions = tls, UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"https://localhost:{Port}"),
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
    }

    /// <summary>
    /// Makes a client the gateway lets in.
    /// </summary>
    /// <param name="name">Its common name.</param>
    /// <returns>The client.</returns>
    public HttpClient Allowed(string name = "odc-worker") => Client(TestCertificates.Issue(Authority, $"CN={name}", PinnedAuthority.ClientUsage));

    /// <summary>
    /// Stops the gateway and reads its whole log.
    /// </summary>
    /// <returns>The text of the log.</returns>
    public async Task<string> StopAndReadLogAsync()
    {
        await StopAsync();
        return await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(LogFolder)), TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        Authority.Dispose();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A file somebody still reads: the system cleans its temporary folder.
        }
    }

    /// <summary>
    /// Stops the gateway once.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task StopAsync()
    {
        if (_isStopped)
        {
            return;
        }

        _isStopped = true;
        await _app.StopAsync(CancellationToken.None);
        await _app.DisposeAsync();
    }
}
