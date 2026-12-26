using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Security;
using ODC.Processing.Hosting;

namespace ODC.Processing.Tests.Support;

/// <summary>
/// The real service on a free port of this machine, with an authority of its own.
/// </summary>
internal sealed class RunningService : IAsyncDisposable
{
    /// <summary>
    /// The files of the service.
    /// </summary>
    private readonly string _folder;

    /// <summary>
    /// The service.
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
    /// <param name="app">The service, started.</param>
    private RunningService(string folder, X509Certificate2 authority, WebApplication app)
    {
        _folder = folder;
        _app = app;
        Authority = authority;
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        Port = new Uri(address).Port;
    }

    /// <summary>
    /// Gets the authority of the service and its clients.
    /// </summary>
    public X509Certificate2 Authority { get; }

    /// <summary>
    /// Gets the port.
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// Gets the folder of the conversions.
    /// </summary>
    public string WorkFolder => Path.Combine(_folder, "work", "odc-processing");

    /// <summary>
    /// Gets the path of the log, whose name gets the day.
    /// </summary>
    public string LogFolder => Path.Combine(_folder, "logs");

    /// <summary>
    /// Starts a service.
    /// </summary>
    /// <param name="prepare">Writes files into its folder and gives settings, each <c>Section:Name=value</c>.</param>
    /// <returns>The service.</returns>
    public static async Task<RunningService> StartAsync(Func<string, IEnumerable<string>>? prepare = null)
    {
        var folder = Directory.CreateTempSubdirectory("odc-processing-").FullName;
        var authority = TestCertificates.Authority("ODC test authority");
        var app = ProcessingApplication.Build([.. Settings(folder, authority), .. prepare?.Invoke(folder) ?? []], new IPEndPoint(IPAddress.Loopback, 0));
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new RunningService(folder, authority, app);
    }

    /// <summary>
    /// Writes the certificates of a service and names them.
    /// </summary>
    /// <param name="folder">Where they go.</param>
    /// <param name="authority">Who issues them.</param>
    /// <returns>The arguments of the command line.</returns>
    public static IReadOnlyList<string> Settings(string folder, X509Certificate2 authority)
    {
        var (certificate, key) = TestCertificates.Issue(authority, "CN=localhost", PinnedAuthority.ServerUsage);
        File.WriteAllText(Path.Combine(folder, "service.crt"), certificate);
        File.WriteAllText(Path.Combine(folder, "service.key"), key);
        File.WriteAllText(Path.Combine(folder, "ca.crt"), authority.ExportCertificatePem());
        return
        [
            $"--Tls:CertificatePath={Path.Combine(folder, "service.crt")}",
            $"--Tls:KeyPath={Path.Combine(folder, "service.key")}",
            $"--Tls:ClientAuthorityPath={Path.Combine(folder, "ca.crt")}",
            "--Tls:AllowedClients:0=odc-web",
            "--Tls:AllowedClients:1=odc-worker",
            $"--Conversion:WorkFolder={Path.Combine(folder, "work")}",
            $"--Recognition:WorkFolder={Path.Combine(folder, "work")}",
            $"--Logs:FilePath={Path.Combine(folder, "logs", "processing-.log")}",
        ];
    }

    /// <summary>
    /// Sends an image.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="content">The upload.</param>
    /// <param name="kind">What the request says it is for.</param>
    /// <param name="area">The part the request names.</param>
    /// <returns>The answer.</returns>
    public static async Task<HttpResponseMessage> SendImageAsync(HttpClient client, HttpContent content, string? kind = "news", string? area = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, ProcessingRoutes.Images)
        {
            Content = content,
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        if (kind is not null)
        {
            request.Headers.Add(ProcessingHeaders.ImageKind, kind);
        }

        if (area is not null)
        {
            request.Headers.Add(ProcessingHeaders.ImageArea, area);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// The reason an answer names.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <returns>The reason, if there is one.</returns>
    public static string? OutcomeOf(HttpResponseMessage response)
        => response.Headers.TryGetValues(ProcessingHeaders.Outcome, out var values) ? values.Single() : null;

    /// <summary>
    /// Reads a file of tests/fixtures/processing.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>The content.</returns>
    public static byte[] Fixture(string name)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "OrganizationalDocumentsCabinet.slnx")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllBytes(Path.Combine(folder.FullName, "tests", "fixtures", "processing", name));
    }

    /// <summary>
    /// Makes a client.
    /// </summary>
    /// <param name="certificate">What it shows, as PEM texts; <see langword="null"/>: nothing.</param>
    /// <param name="protocols">The versions of TLS it speaks.</param>
    /// <returns>The client.</returns>
    public HttpClient Client((string Certificate, string Key)? certificate, SslProtocols protocols = SslProtocols.Tls12 | SslProtocols.Tls13)
    {
        var tls = new SslClientAuthenticationOptions
        {
            EnabledSslProtocols = protocols,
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
    /// Makes a client the service lets in.
    /// </summary>
    /// <param name="name">Its common name.</param>
    /// <returns>The client.</returns>
    public HttpClient Allowed(string name = "odc-web") => Client(TestCertificates.Issue(Authority, $"CN={name}", PinnedAuthority.ClientUsage));

    /// <summary>
    /// Stops the service, so that its log is whole.
    /// </summary>
    /// <returns>A task.</returns>
    public async Task StopAsync()
    {
        if (_isStopped)
        {
            return;
        }

        _isStopped = true;
        await _app.StopAsync(CancellationToken.None);
        await _app.DisposeAsync();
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
            // A program a failed test left behind: the system cleans its temporary folder.
        }
    }
}
