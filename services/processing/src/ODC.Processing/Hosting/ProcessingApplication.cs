using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using ODC.Processing.Conversions;
using ODC.Processing.Core.Images;
using ODC.Processing.Core.Lanes;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Security;
using ODC.Processing.Images;
using ODC.Processing.Logging;
using ODC.Processing.Options;
using ODC.Processing.Recognition;
using ODC.Processing.Workbooks;

namespace ODC.Processing.Hosting;

/// <summary>
/// Puts the service together: one listener with mutual TLS and HTTP/2, five addresses, nothing else.
/// </summary>
internal static class ProcessingApplication
{
    /// <summary>
    /// The port of the service.
    /// </summary>
    public const int Port = 8443;

    /// <summary>
    /// The most requests one connection carries at once.
    /// </summary>
    private const int StreamsPerConnection = 32;

    /// <summary>
    /// How much of a body arrives before somebody reads it.
    /// </summary>
    private const int StreamWindow = 128 * 1024;

    /// <summary>
    /// Builds the service.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="endpoint">Where it listens instead of the port 8443 of every address (the tests).</param>
    /// <returns>The service, not started yet.</returns>
    public static WebApplication Build(string[] args, IPEndPoint? endpoint = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        var settings = ServiceSettings.Read(builder.Configuration);
        var certificate = PemCertificates.LoadWithKey(settings.Tls.CertificatePath, settings.Tls.KeyPath);
        var gate = new ClientGate(PinnedAuthority.Load(settings.Tls.ClientAuthorityPath), settings.Tls.AllowedClients);
        ServiceLog.Add(builder, settings.Logs);

        // Addresses of the environment (the base image sets ASPNETCORE_HTTP_PORTS) never open a second listener.
        builder.WebHost.PreferHostingUrls(false);
        builder.WebHost.ConfigureKestrel(kestrel => Listen(kestrel, endpoint, certificate, gate));

        var services = builder.Services;
        services.AddSingleton(settings.Conversion);
        services.AddSingleton(settings.Recognition);
        services.AddSingleton(settings.Workbooks);
        services.AddSingleton(TimeProvider.System);

        // Made by the container, so it is disposed of with the service.
        services.AddSingleton(_ => gate);
        services.AddSingleton(_ => EncoderOf(settings.Images));
        services.AddSingleton<DocumentConverter>();
        services.AddHostedService<ConverterStart>();
        services.AddSingleton<ScanRecognizer>();
        services.AddHostedService<RecognizerStart>();
        services.AddSingleton<WorkbookLane>();

        var app = builder.Build();
        app.UseMiddleware<RequestGate>();
        app.UseRouting();
        app.MapGet(ProcessingRoutes.Health, static () => Results.Text("Healthy"));
        app.MapPost(ProcessingRoutes.Images, ImagesEndpoint.HandleAsync).WithMetadata(new RequestSizeLimitAttribute(ProcessingLimits.MaxImageBytes));
        app.MapPost(ProcessingRoutes.DocxToPdf, DocxToPdfEndpoint.HandleAsync).WithMetadata(new RequestSizeLimitAttribute(ProcessingLimits.MaxDocumentBytes));
        app.MapPost(ProcessingRoutes.Recognitions, RecognitionEndpoint.HandleAsync).WithMetadata(new RequestSizeLimitAttribute(ProcessingLimits.MaxScanBytes));
        app.MapPost(ProcessingRoutes.Workbooks, WorkbooksEndpoint.HandleAsync).WithMetadata(new RequestSizeLimitAttribute(ProcessingLimits.MaxTableBytes));
        return app;
    }

    /// <summary>
    /// The encoder with its two lanes.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The encoder.</returns>
    private static ImageEncoder EncoderOf(ImageOptions options)
        => new(
            new WorkLane(options.Concurrent, options.Waiting, ImageEncoder.QueueWait),
            new WorkLane(options.ConcurrentProfilePhotos, options.Waiting, ImageEncoder.QueueWait));

    /// <summary>
    /// Opens the one listener.
    /// </summary>
    /// <param name="kestrel">The server.</param>
    /// <param name="endpoint">Where it listens, or <see langword="null"/> for the usual port.</param>
    /// <param name="certificate">The certificate of the service.</param>
    /// <param name="gate">Who is let in.</param>
    private static void Listen(KestrelServerOptions kestrel, IPEndPoint? endpoint, X509Certificate2 certificate, ClientGate gate)
    {
        // The section "Kestrel" of a configuration could open other listeners: it is not read.
        _ = kestrel.Configure(new ConfigurationBuilder().Build());
        kestrel.AddServerHeader = false;
        var limits = kestrel.Limits;
        limits.MaxConcurrentConnections = 64;
        limits.MaxRequestBodySize = ProcessingLimits.MaxImageBytes;
        limits.MaxRequestHeadersTotalSize = 8 * 1024;
        limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
        limits.Http2.MaxStreamsPerConnection = StreamsPerConnection;

        // The uploads that wait for a turn are not read, and each may fill its own window: the window of the connection holds
        // them all, or they would keep the bytes of the one being worked on out.
        limits.Http2.InitialStreamWindowSize = StreamWindow;
        limits.Http2.InitialConnectionWindowSize = StreamWindow * (StreamsPerConnection + 1);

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
