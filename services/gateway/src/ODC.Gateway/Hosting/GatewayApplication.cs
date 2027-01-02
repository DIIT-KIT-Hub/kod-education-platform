using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using ODC.Channels.Core.Protocol;
using ODC.Channels.Core.Telegram;
using ODC.Gateway.Logging;
using ODC.Gateway.Telegram;
using ODC.Processing.Core.Security;

namespace ODC.Gateway.Hosting;

/// <summary>
/// Puts the gateway together: one listener with mutual TLS and HTTP/2, three addresses, nothing else, and one server it calls.
/// </summary>
internal static class GatewayApplication
{
    /// <summary>
    /// The port of the gateway.
    /// </summary>
    public const int Port = 8443;

    /// <summary>
    /// Builds the gateway.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="endpoint">Where it listens instead of the port 8443 of every address (the tests).</param>
    /// <param name="telegram">Stands in for Telegram (the tests). No setting leads the gateway, and the token, elsewhere.</param>
    /// <returns>The gateway, not started yet.</returns>
    public static WebApplication Build(string[] args, IPEndPoint? endpoint = null, HttpMessageHandler? telegram = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        var settings = ServiceSettings.Read(builder.Configuration);
        var certificate = PemCertificates.LoadWithKey(settings.Tls.CertificatePath, settings.Tls.KeyPath);
        var gate = new ClientGate(PinnedAuthority.Load(settings.Tls.ClientAuthorityPath), settings.Tls.AllowedClients);
        var token = BotToken.Read(settings.Telegram.BotTokenPath);
        ServiceLog.Add(builder, settings.Logs);

        // Addresses of the environment (the base image sets ASPNETCORE_HTTP_PORTS) never open a second listener.
        builder.WebHost.PreferHostingUrls(false);
        builder.WebHost.ConfigureKestrel(kestrel => Listen(kestrel, endpoint, certificate, gate));

        // Made by the container, so what has to be is disposed of with the service.
        var services = builder.Services;
        services.AddSingleton(settings.Telegram);
        services.AddSingleton(new LinkHosts(settings.Telegram.GetLinkHostNames()));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => gate);
        services.AddSingleton(_ => new TelegramLanes(settings.Telegram.ConcurrentMessages));
        services.AddSingleton(_ => ClientOf(telegram ?? CreateHandler()));
        services.AddSingleton(provider =>
        {
            var client = provider.GetRequiredService<HttpClient>();
            return new TelegramApi(() => client, () => token, provider.GetRequiredService<TimeProvider>());
        });

        var app = builder.Build();
        app.UseMiddleware<RequestGate>();
        app.UseRouting();
        app.MapGet(GatewayRoutes.Health, static () => Results.Text("Healthy"));
        app.MapPost(GatewayRoutes.TelegramUpdates, UpdatesEndpoint.HandleAsync).WithMetadata(new RequestSizeLimitAttribute(GatewayLimits.MaxBody));
        app.MapPost(GatewayRoutes.TelegramMessages, MessagesEndpoint.HandleAsync).WithMetadata(new RequestSizeLimitAttribute(GatewayLimits.MaxBody));
        return app;
    }

    /// <summary>
    /// Makes the client of the Bot API. It is not one of the factory, whose loggers write addresses.
    /// </summary>
    /// <param name="handler">The connections.</param>
    /// <returns>The client.</returns>
    private static HttpClient ClientOf(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        TelegramApi.Prepare(client);
        return client;
    }

    /// <summary>
    /// The connections to Telegram: straight to it, no proxy, no redirect to follow, no cookie and no trace of the cabinet.
    /// </summary>
    /// <returns>The handler.</returns>
    private static SocketsHttpHandler CreateHandler() => new()
    {
        ActivityHeadersPropagator = null,
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        MaxResponseHeadersLength = 16,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        UseCookies = false,
        UseProxy = false,
    };

    /// <summary>
    /// Opens the one listener.
    /// </summary>
    /// <param name="kestrel">The server.</param>
    /// <param name="endpoint">Where it listens, or <see langword="null"/> for the usual port.</param>
    /// <param name="certificate">The certificate of the gateway.</param>
    /// <param name="gate">Who is let in.</param>
    private static void Listen(KestrelServerOptions kestrel, IPEndPoint? endpoint, X509Certificate2 certificate, ClientGate gate)
    {
        // The section "Kestrel" of a configuration could open other listeners: it is not read.
        _ = kestrel.Configure(new ConfigurationBuilder().Build());
        kestrel.AddServerHeader = false;
        var limits = kestrel.Limits;
        limits.MaxConcurrentConnections = 64;
        limits.MaxRequestBodySize = GatewayLimits.MaxBody;
        limits.MaxRequestHeadersTotalSize = 8 * 1024;
        limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
        limits.Http2.MaxStreamsPerConnection = 32;
        if (endpoint is null)
        {
            kestrel.ListenAnyIP(Port, Secure);
        }
        else
        {
            kestrel.Listen(endpoint, Secure);
        }

        void Secure(ListenOptions listen)
        {
            listen.Protocols = HttpProtocols.Http2;
            listen.UseHttps(new HttpsConnectionAdapterOptions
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
        }
    }
}
