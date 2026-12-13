using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.PublicApi;
using ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;
using ODC.Modules.Documents.Signing.Commands.SaveSignedFile;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Endpoints;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Organizations.Contracts.Services;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.Platform.Shared.Signatures;

namespace ODC.Modules.Documents;

/// <summary>
/// Documents with signing routes and qualified electronic signatures: the documents, their verification on the
/// server, the file signing tool with its relay and trust list, and the home page.
/// </summary>
public sealed class DocumentsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Documents";

    /// <inheritdoc />
    public ModuleData Data { get; } = new(
        [typeof(TrustApproval), typeof(TaxNumberConfirmation)],
        [typeof(Document), typeof(DocumentSigner), typeof(DocumentSignature), typeof(AnnulledSignature), typeof(SignedFile), typeof(SignedFileOriginal), typeof(SignedFileReservation)],
        static builder =>
        {
            builder.Properties<DocumentKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<DocumentStatus>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<SigningMode>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<SignerStatus>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<SignatureFormat>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<SignaturePackaging>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<KeyMediaType>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<TrustApprovalKind>().HaveConversion<string>().HaveMaxLength(32);
        });

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<DocumentService>();
        services.AddScoped<IParticipationEvidence, RouteParticipation>();
        services.AddScoped<IDocumentNumberGenerator, DocumentNumberGenerator>();

        // The relay: per person (else per client), so a page cannot flood the authorities through the server.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.EuSignProxy;
            options.AddPolicy(EuSignProxyEndpoint.RateLimitPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    $"eusign:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) }));
        });

        // ...and the server's lane, so the exchanges held in memory are bounded whoever sends them (review R3-X03).
        services.AddSingleton<RelayLane>();
        services.AddSingleton(static _ => new PdfInspection(PdfLimits.Default));
        services.AddSingleton(static _ => new XadesInspection(XadesLimits.Default));
        services.AddSingleton<ISignatureVerifier, DocumentSignatureVerifier>();

        // The files the signing tool keeps: saves under way per person, the server's lane, the quotas, their life.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<SigningOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.SignedFiles.ConcurrentSavesPerPerson;
            options.AddPolicy(SaveSignedFileEndpoint.RateLimitPolicy, context => SaveSignedFileEndpoint.Partition(context, limit));
        });
        services.AddSingleton<SignedFileChecks>();
        services.AddScoped<SignedFileQuota>();
        services.AddScoped<SignerTaxNumbers>();
        services.AddSingleton<TaxNumberChallenges>();

        // The confirmations of a taxpayer number: per person (else per client), each verifies a signature.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.TaxNumberConfirmations;
            options.AddPolicy(ConfirmTaxNumberEndpoint.RateLimitPolicy, context => ConfirmTaxNumberEndpoint.Partition(context, limit));
        });
        services.AddScoped<SignedFileRetention>();
        services.AddHostedService<SignedFileRetentionService>();

        services.AddOptions<SigningOptions>().BindConfiguration(SigningOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<SigningOptions>, SigningSettings>();
        services.AddHttpClient(EuSignProxyEndpoint.HttpClientName, static (sp, client) =>
                client.Timeout = EuSignProxyEndpoint.Timeout(sp.GetRequiredService<IOptions<SigningOptions>>().Value))
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.None,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                UseCookies = false,
                UseProxy = false,
                ConnectCallback = PublicAddresses.ConnectAsync,
            });

        services.AddSingleton<TrustListStore>();
        services.AddSingleton<ICertificateTrust, QualifiedCertificateTrust>();
        services.AddSingleton<IitSignatureVerifier>();
        services.AddSingleton<INationalSignatures>(static provider => provider.GetRequiredService<IitSignatureVerifier>());
        services.AddSingleton<TrustDecisions>();
        services.AddSingleton<ITrustListApproval, TrustListApproval>();
        services.AddHostedService<TrustListRefreshService>();
        services.AddSingleton<ISigningLibraryIntegrity, SigningLibraryIntegrity>();
        services.AddHostedService<SigningLibraryCheckService>();

        // Straight to the publisher (no proxy of the system, which could answer in its place) and to a public address only.
        services.AddHttpClient(TrustListRefreshService.HttpClientName, static client => client.Timeout = TimeSpan.FromMinutes(2))
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = false,
                ConnectCallback = PublicAddresses.ConnectAsync,
            });

        services.AddScoped<DocumentVisibility>();
        services.AddScoped<DocumentFacts>();
        services.AddScoped<IDocumentFacts>(static provider => provider.GetRequiredService<DocumentFacts>());
        services.AddScoped<IOrganizationContent>(static provider => provider.GetRequiredService<DocumentFacts>());
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapEuSignProxy();
        endpoints.MapTrustList();
    }
}
