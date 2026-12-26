using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Modules;
using ODC.Processing.Core.Security;

namespace ODC.Web.BackChannel;

/// <summary>
/// The second listener of the authentication server (<c>Authentication:Server:Listen</c>): HTTP/2 with mutual TLS, for the web
/// processes alone. The site's own listeners stay as <c>urls</c> names them.
/// </summary>
internal static partial class BackChannelListener
{
    /// <summary>
    /// The setting with the addresses of the process.
    /// </summary>
    private const string Urls = "urls";

    /// <summary>
    /// The setting with its http ports, read when there are no addresses.
    /// </summary>
    private const string HttpPorts = "http_ports";

    /// <summary>
    /// The setting with its https ports, read when there are no addresses.
    /// </summary>
    private const string HttpsPorts = "https_ports";

    /// <summary>
    /// The port that tells the redirect to https to do nothing (the framework's own value for a port it does not find).
    /// </summary>
    private const int NoHttpsPort = -1;

    /// <summary>
    /// How long before its end the certificate of the server is warned about.
    /// </summary>
    private static readonly TimeSpan CertificateNotice = TimeSpan.FromDays(30);

    /// <summary>
    /// Adds the listener to an authentication server; does nothing in another role. Its settings are read only as the server
    /// begins to listen, after the start has checked them.
    /// </summary>
    /// <param name="builder">The builder of the host.</param>
    /// <returns>The builder.</returns>
    public static WebApplicationBuilder AddBackChannelListener(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (ProcessRoles.Read(builder.Configuration) != ProcessRole.Auth)
        {
            return builder;
        }

        builder.Services.AddSingleton(static provider =>
        {
            var options = provider.GetRequiredService<IOptions<AuthServerOptions>>().Value;
            return new ClientGate(PinnedAuthority.Load(options.CertificateAuthorityPath), options.AllowedClients);
        });

        // A listener made in code takes the place of the addresses of the settings, so these are opened in code too — but for
        // those of the section Kestrel, which the server opens beside any.
        IReadOnlyList<BindingAddress> site = [];
        if (!builder.Configuration.GetSection("Kestrel:Endpoints").GetChildren().Any())
        {
            site = [.. ReadAddresses(builder.Configuration).Select(Parse)];
            foreach (var key in (string[])[Urls, HttpPorts, HttpsPorts])
            {
                _ = builder.WebHost.UseSetting(key, string.Empty);
            }
        }

        KeepRedirectOffTheBackChannel(builder, site);
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            foreach (var address in site)
            {
                Listen(kestrel, address);
            }

            ListenToWebProcesses(kestrel);
        });
        return builder;
    }

    /// <summary>
    /// Reads the addresses the server would open by itself, by the framework's own order: the addresses, else the ports, else
    /// its default.
    /// </summary>
    /// <param name="configuration">The settings.</param>
    /// <returns>The addresses.</returns>
    private static List<string> ReadAddresses(ConfigurationManager configuration)
    {
        var addresses = Split(configuration[Urls]);
        if (addresses.Count == 0)
        {
#pragma warning disable S5332 // The framework's own reading of its port settings is repeated: these addresses would be opened anyway, behind the proxy.
            addresses = [.. Split(configuration[HttpPorts]).Select(static port => $"http://*:{port}"), .. Split(configuration[HttpsPorts]).Select(static port => $"https://*:{port}")];
#pragma warning restore S5332
        }

        return addresses.Count == 0 ? ["http://localhost:5000"] : addresses;
    }

    /// <summary>
    /// Splits a list of the settings.
    /// </summary>
    /// <param name="value">The list, separated by semicolons.</param>
    /// <returns>Its parts.</returns>
    private static List<string> Split(string? value)
        => [.. (value ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>
    /// Reads one address.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>Its parts.</returns>
    private static BindingAddress Parse(string address)
    {
        BindingAddress parsed;
        try
        {
            parsed = BindingAddress.Parse(address);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException($"The address '{address}' (urls) cannot be read.", exception);
        }

        var isHttp = string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) || IsHttps(parsed);
        return isHttp && parsed.PathBase.Length == 0 && !parsed.IsNamedPipe
            ? parsed
            : throw new InvalidOperationException($"The authentication server cannot listen at '{address}' (urls): name an http or https address, or a Unix socket, without a path.");
    }

    /// <summary>
    /// Whether an address is of https.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The result.</returns>
    private static bool IsHttps(BindingAddress address) => string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Names the https port of the site for the redirect. Left to itself the framework takes it from the listeners, and the only
    /// one with TLS behind a proxy is the back channel's: a plain request (a health probe) would be sent there.
    /// </summary>
    /// <param name="builder">The builder of the host.</param>
    /// <param name="site">The addresses of the site.</param>
    private static void KeepRedirectOffTheBackChannel(WebApplicationBuilder builder, IReadOnlyList<BindingAddress> site)
    {
        if (!string.IsNullOrEmpty(builder.Configuration["https_port"]))
        {
            return;
        }

        var port = site.Where(IsHttps).Select(static address => address.Port).FirstOrDefault(NoHttpsPort);
        builder.Services.PostConfigure<HttpsRedirectionOptions>(options => options.HttpsPort ??= port);
    }

    /// <summary>
    /// Opens an address of the site as the server itself would.
    /// </summary>
    /// <param name="kestrel">The server.</param>
    /// <param name="address">The address.</param>
    private static void Listen(KestrelServerOptions kestrel, BindingAddress address)
    {
        if (address.IsUnixPipe)
        {
            kestrel.ListenUnixSocket(address.UnixPipePath, Secure);
        }
        else if (string.Equals(address.Host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            kestrel.ListenLocalhost(address.Port, Secure);
        }
        else if (IPAddress.TryParse(address.Host, out var ip))
        {
            kestrel.Listen(ip, address.Port, Secure);
        }
        else
        {
            // "*", "+" and any name mean every address, as in the server's own reading.
            kestrel.ListenAnyIP(address.Port, Secure);
        }

        void Secure(ListenOptions listen)
        {
            if (IsHttps(address))
            {
                _ = listen.UseHttps();
            }
        }
    }

    /// <summary>
    /// Opens the back channel: a client that shows no certificate of the authority with an allowed name does not get past the
    /// handshake.
    /// </summary>
    /// <param name="kestrel">The server.</param>
    private static void ListenToWebProcesses(KestrelServerOptions kestrel)
    {
        var services = kestrel.ApplicationServices;
        var options = services.GetRequiredService<IOptions<AuthServerOptions>>().Value;
        var gate = services.GetRequiredService<ClientGate>();
        var certificate = PemCertificates.LoadWithKey(options.CertificatePath, options.CertificateKeyPath);
        WarnOfEnd(services, certificate);
        kestrel.Listen(IPEndPoint.Parse(options.Listen), listen =>
        {
            listen.Protocols = HttpProtocols.Http2;
            _ = listen.UseHttps(new HttpsConnectionAdapterOptions
            {
                ServerCertificate = certificate,
                SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                ClientCertificateMode = ClientCertificateMode.RequireCertificate,
                CheckCertificateRevocation = false,
                HandshakeTimeout = TimeSpan.FromSeconds(10),

                // The verdict is the gate's alone: what the platform thinks of the chain is not asked.
                ClientCertificateValidation = (client, _, _) => gate.Admit(client) is not null,
                OnAuthenticate = (_, ssl) => ssl.CertificateChainPolicy = gate.Policy(),
            });

            // After the handshake: only a client that was let in carries the mark.
            _ = listen.Use(static next => connection =>
            {
                connection.Features.Set(new BackChannelConnection());
                return next(connection);
            });
        });
    }

    /// <summary>
    /// Warns of a certificate that ends soon.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="certificate">The certificate.</param>
    private static void WarnOfEnd(IServiceProvider services, X509Certificate2 certificate)
    {
        var ends = new DateTimeOffset(certificate.NotAfter);
        if (ends - services.GetRequiredService<TimeProvider>().GetUtcNow() < CertificateNotice)
        {
            LogCertificateEnds(services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(BackChannelListener)), ends);
        }
    }

    /// <summary>
    /// Logs a certificate that ends soon.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="ends">Its end.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The certificate of the authentication server (Authentication:Server:CertificatePath) ends at {Ends}: replace it and restart the server, or no sign-in will be renewed")]
    private static partial void LogCertificateEnds(ILogger logger, DateTimeOffset ends);
}
