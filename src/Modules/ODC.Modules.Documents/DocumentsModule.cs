using System.Net;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Endpoints;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Endpoints;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Endpoints;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Composition.Endpoints;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Endpoints;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Endpoints;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Annulment.Endpoints;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.Capture.Endpoints;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Modules.Documents.Documents.Comments.Domain;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Endpoints;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Endpoints;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Endpoints;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Endpoints;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Import.Endpoints;
using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Options;
using ODC.Modules.Documents.Documents.Packages.Endpoints;
using ODC.Modules.Documents.Documents.PrintedForms.Endpoints;
using ODC.Modules.Documents.Documents.Reassignment.Endpoints;
using ODC.Modules.Documents.Documents.Register.Endpoints;
using ODC.Modules.Documents.Documents.Seals.Endpoints;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Endpoints;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Domain;
using ODC.Modules.Documents.Documents.Verification.Endpoints;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Modules.Documents.Documents.Views.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Endpoints;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Home.Endpoints;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Letterheads.Endpoints;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Modules.Documents.Packs.Endpoints;
using ODC.Modules.Documents.Packs.Services;
using ODC.Modules.Documents.PublicApi;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Endpoints;
using ODC.Modules.Documents.Registration.Services;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Endpoints;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Endpoints;
using ODC.Modules.Documents.SavedRoutes.Services;
using ODC.Modules.Documents.SignerGroups.Domain;
using ODC.Modules.Documents.SignerGroups.Endpoints;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Endpoints;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Modules.Documents.Substitution.Endpoints;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Endpoints;
using ODC.Modules.Documents.Templates.Services;
using ODC.Modules.Organizations.Contracts.Services;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Net;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Security;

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
        [typeof(Appeal), typeof(AppealAction), typeof(AppealFile), typeof(AppealNotice), typeof(AppealTopic), typeof(NonWorkingDay), typeof(DealRoom), typeof(DealRoomCounterparty), typeof(DealRoomMember), typeof(DealRoomDocument), typeof(DealRoomEvent), typeof(DealRoomOffer), typeof(ContractTerms), typeof(ContractTermChange), typeof(ContractNotice), typeof(InvitedSigner), typeof(SentVersionInvited), typeof(ExternalInvitation), typeof(ExternalProof), typeof(ExternalDeadlineNotice), typeof(Document), typeof(DocumentSigner), typeof(DocumentRouteAddress), typeof(MemberAbsence), typeof(SignerGroup), typeof(SignerGroupMember), typeof(DocumentSignature), typeof(AnnulledSignature), typeof(DocumentRefusal), typeof(SentVersion), typeof(SentVersionSigner), typeof(SignedFile), typeof(SignedFileOriginal), typeof(SignedFileReservation), typeof(SavedRoute), typeof(SavedRouteSigner), typeof(DocumentView), typeof(DocumentComment), typeof(DocumentVerificationCode), typeof(DocumentDeadlineChange), typeof(DocumentDeadlineNotice), typeof(DocumentType), typeof(DocumentTypeCounter), typeof(DocumentTag), typeof(SentVersionTag), typeof(DocumentLink), typeof(Counterparty), typeof(CounterpartyContact), typeof(DocumentCounterparty), typeof(SentVersionCounterparty), typeof(DocumentText), typeof(DocumentTemplate), typeof(Letterhead), typeof(InstalledDocumentPack), typeof(CaseFile), typeof(LegalHold), typeof(DestructionAct), typeof(DestructionActCase), typeof(DestroyedDocument), typeof(DestroyedDocumentLink), typeof(DestroyedFile), typeof(DocumentIntegrityCheck), typeof(CaseEvidence), typeof(CaseEvidenceFile), typeof(LongTermCopy), typeof(LongTermCopyStamp), typeof(RegistrationJournal), typeof(RegistrationJournalUnit), typeof(RegistrationJournalCounter), typeof(DocumentRegistration), typeof(DocumentImport), typeof(ImportedSignature), typeof(Resolution), typeof(ResolutionAssignee), typeof(ResolutionAnswer), typeof(ResolutionDueChange), typeof(ResolutionControlChange), typeof(ResolutionSignature), typeof(ResolutionNotice), typeof(AcquaintanceRound), typeof(AcquaintanceSource), typeof(AcquaintanceEntry), typeof(AcquaintanceSignature), typeof(AcquaintanceNotice)],
        static builder =>
        {
            builder.Properties<LetterheadKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<LetterheadLayout>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<CounterpartyKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<DocumentLinkKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<DocumentStatus>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<ParticipantRole>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<RouteSourceKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<SignatureKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<SignerStatus>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<SignatureFormat>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<SignaturePackaging>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<KeyMediaType>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<TrustApprovalKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<SignatureCheck>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AnnulmentReason>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<DeadlineNoticeKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DocumentFlow>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<CorrespondenceWay>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<DocumentNumbering>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DocumentTextSource>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DocumentTextState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AcquaintanceRoundState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AcquaintanceEntryState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AcquaintanceSourceKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AcquaintanceNoticeKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DocumentOrigin>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ImportVerdict>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ImportReason>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<ImportTimeSource>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<ResolutionState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ResolutionPart>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ResolutionPartState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<CaseFileState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<CaseRetentionKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<DestructionActState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<IntegrityFailure>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<EvidenceDigest>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<EvidenceFailure>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<EvidenceObjectKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<LongTermCopyForm>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<LongTermCopyFailure>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<ExternalInvitationState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ContractProlongation>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ContractClosure>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ContractField>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<ContractNoticeKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DealRoomState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DealRoomRole>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DealRoomEventKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<DealOfferState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AppealKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<AppealWay>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AppealState>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AppealOutcome>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AppealActionKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AppealReturnReason>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<AppealSetAsideReason>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<RequestExtensionGround>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<AppealDueSubject>().HaveConversion<string>().HaveMaxLength(16);
        })
    {
        AppendOnly = [typeof(TrustApproval), typeof(TaxNumberConfirmation)],
        Work = [typeof(Document), typeof(Appeal)],
    };

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<DocumentService>();
        services.AddScoped<DocumentFiles>();
        services.AddOptions<DocumentRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<SubmissionLimits>();
        services.AddScoped<SavedRouteService>();
        services.AddScoped<RouteConditions>();
        services.AddScoped<IParticipationEvidence, RouteParticipation>();
        services.AddScoped<DocumentTypeService>();
        services.AddScoped<IDocumentNumberGenerator, DocumentNumberGenerator>();

        services.AddOptions<SigningRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        // The relay: per person (else per client), so a page cannot flood the authorities through the server.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<SigningRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.EuSignProxy;
            options.AddPolicy(SigningRateLimitPolicies.EuSignProxy, context =>
                PersonRateLimits.Within(context, SigningRateLimitPolicies.EuSignProxy, limit, TimeSpan.FromMinutes(1)));
        });

        // The relay of people without an account: per client address, in a lane of their own.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<SigningOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.PublicTool.RequestsPerAddress;
            options.AddPolicy(SigningRateLimitPolicies.VisitorEuSignProxy, context =>
                PersonRateLimits.Within(context, SigningRateLimitPolicies.VisitorEuSignProxy, limit, TimeSpan.FromMinutes(1)));
        });
        services.AddSingleton<VisitorRelay>();

        // ...and the server's lane, so the exchanges held in memory are bounded whoever sends them (review R3-X03).
        services.AddSingleton<RelayLane>();
        services.AddSingleton(static _ => new PdfInspection(PdfLimits.Default));
        services.AddSingleton(static _ => new XadesInspection(XadesLimits.Default));
        services.AddSingleton<ISignatureVerifier, DocumentSignatureVerifier>();
        services.AddSingleton<ISignatureInspector, DocumentSignatureVerifier>();
        services.AddSingleton<ICadesCopyVerifier, DocumentSignatureVerifier>();
        services.AddSingleton<IXadesCopyVerifier, DocumentSignatureVerifier>();

        // The signatures of documents: one at a time per person (refused before the upload is read), the server's lane.
        services.AddOptions<RateLimiterOptions>().Configure(static options =>
            options.AddPolicy(DocumentRateLimitPolicies.DocumentSignatures, static context => PersonRateLimits.AtOnce(context, DocumentRateLimitPolicies.DocumentSignatures, 1)));
        services.AddSingleton<DocumentSignatureChecks>();

        // The decisions made without a signature (an approval, its refusal, an acknowledgement): one at a time per person.
        services.AddOptions<RateLimiterOptions>().Configure(static options =>
            options.AddPolicy(DocumentRateLimitPolicies.DocumentDecisions, static context => PersonRateLimits.AtOnce(context, DocumentRateLimitPolicies.DocumentDecisions, 1)));
        services.AddScoped<RouteDecisions>();

        // The files the signing tool keeps: saves under way per person, the server's lane, the quotas, their life.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<SigningOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.SignedFiles.ConcurrentSavesPerPerson;
            options.AddPolicy(SigningRateLimitPolicies.SignedFiles, context => PersonRateLimits.AtOnce(context, SigningRateLimitPolicies.SignedFiles, limit));
        });
        services.AddSingleton<SignedFileChecks>();
        services.AddScoped<SignedFileQuota>();
        services.AddScoped<SignedFileCleanup>();
        services.AddScoped<SignerTaxNumbers>();
        services.AddSingleton<TaxNumberChallenges>();

        // The confirmations of a taxpayer number: per person (else per client), each verifies a signature.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<SigningRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.TaxNumberConfirmations;
            options.AddPolicy(SigningRateLimitPolicies.TaxNumberConfirmations, context => PersonRateLimits.Within(context, SigningRateLimitPolicies.TaxNumberConfirmations, limit, TimeSpan.FromHours(1)));
        });
        services.AddScoped<SignedFileRetention>();
        services.AddBackgroundWork<SignedFileRetentionService>(WorkPlace.Worker, DuringMaintenance.Pauses);

        // Which stored files are still named: the platform deletes the others a day later.
        services.AddSingleton<IStoredFileReferences, DocumentFileReferences>();

        services.AddOptions<SigningOptions>().BindConfiguration(SigningOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<SigningOptions>, SigningSettings>();
        services.AddHttpClient(EuSignRelay.HttpClientName, static (sp, client) =>
                client.Timeout = EuSignRelay.Timeout(sp.GetRequiredService<IOptions<SigningOptions>>().Value))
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
        services.AddSingleton<QualifiedCertificateTrust>();
        services.AddSingleton<ICertificateTrust>(static provider => provider.GetRequiredService<QualifiedCertificateTrust>());
        services.AddSingleton<IValidationDataSource>(static provider => provider.GetRequiredService<QualifiedCertificateTrust>());

        // The questions to the CAs (OCSP, revocation lists): to public addresses only, no redirects.
        services.AddSingleton<CertificateStatus>();
        services.AddHttpClient(CertificateStatus.HttpClientName, static client => client.Timeout = CertificateStatus.RequestTimeout)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.None,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                UseCookies = false,
                UseProxy = false,
                ConnectCallback = PublicAddresses.ConnectAsync,
            });
        services.AddSingleton<IitSignatureVerifier>();
        services.AddSingleton<INationalSignatures>(static provider => provider.GetRequiredService<IitSignatureVerifier>());
        services.AddSingleton<TrustDecisions>();
        services.AddSingleton<ITrustListApproval, TrustListApproval>();
        services.AddBackgroundWork<TrustListRefreshService>(WorkPlace.Web, DuringMaintenance.Continues);
        services.AddSingleton<ISigningLibraryIntegrity, SigningLibraryIntegrity>();
        services.AddBackgroundWork<SigningLibraryCheckService>(WorkPlace.Web, DuringMaintenance.Continues);

        // The readiness of the signing (/health/ready), where signatures are verified: with the requests. It keeps its answer,
        // so it is one instance.
        if (services.FindProcessRole().ServesRequests)
        {
            services.AddSingleton<SigningHealthCheck>();
            services.AddHealthChecks().AddCheck<SigningHealthCheck>("signing", tags: [HealthCheckTags.Ready]);
        }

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
        services.AddScoped<IDocumentReader, DocumentReader>();

        services.AddDocumentCard();
        services.AddDocumentVerification();
        services.AddDeadlines();
        services.AddCounterparties();
        services.AddSubstitution();
        services.AddDocumentSearch();
        services.AddDocumentCapture();
        services.AddDocumentTemplates();
        services.AddLetterheads();
        services.AddDocumentPacks();
        services.AddComposition();
        services.AddAcquaintance();
        services.AddDocumentImport();
        services.AddResolutions();
        services.AddRegistration();
        services.AddCaseFiles();
        services.AddExternalSigning();
        services.AddSeals();
        services.AddContracts();
        services.AddAnnulment();
        services.AddAppeals();
        services.AddDealRooms();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapDocuments();
        endpoints.MapDashboard();
        endpoints.MapSavedRoutes();
        endpoints.MapDocumentTypes();
        endpoints.MapEuSign();
        endpoints.MapPublicSigning();
        endpoints.MapSigning();
        endpoints.MapDocumentRegister();
        endpoints.MapDocumentCard();
        endpoints.MapAnnexes();
        endpoints.MapDocumentVerification();
        endpoints.MapPrintedForms();
        endpoints.MapDeadlines();
        endpoints.MapCounterparties();
        endpoints.MapDocumentReassignment();
        endpoints.MapAbsences();
        endpoints.MapSignerGroups();
        endpoints.MapDocumentSearch();
        endpoints.MapDocumentCapture();
        endpoints.MapDocumentTemplates();
        endpoints.MapLetterheads();
        endpoints.MapDocumentPacks();
        endpoints.MapComposition();
        endpoints.MapAcquaintance();
        endpoints.MapDocumentImport();
        endpoints.MapResolutions();
        endpoints.MapRegistration();
        endpoints.MapCaseFiles();
        endpoints.MapExternalSigning();
        endpoints.MapSeals();
        endpoints.MapContracts();
        endpoints.MapAnnulment();
        endpoints.MapAppeals();
        endpoints.MapDealRooms();
    }
}
