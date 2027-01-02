using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Annulment.Commands.StartAnnulment;

/// <summary>
/// Writes the act, stores it as a document sent to the parties and marks the original in the same save.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="organization">The organization, which the act names.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="packages">Reads the document with its annexes.</param>
/// <param name="rules">What must hold for an annulment to begin.</param>
/// <param name="outcome">Records the annulment on the document.</param>
/// <param name="types">The types of documents.</param>
/// <param name="submissions">How often documents may be sent.</param>
/// <param name="invitations">Whether people without an account may be invited now.</param>
/// <param name="files">The space of document files and what becomes of an unsaved one.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="scan">Looks for malware in the file: the reason and the titles in it were typed by people.</param>
/// <param name="numbers">The registration number generator.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class StartAnnulmentHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    OrganizationContext organization,
    DocumentService desk,
    DocumentVisibility visibility,
    DocumentPackages packages,
    AnnulmentRules rules,
    AnnulmentOutcome outcome,
    DocumentTypeService types,
    SubmissionLimits submissions,
    ExternalInvitations invitations,
    DocumentFiles files,
    IFileStorage storage,
    UploadScan scan,
    IDocumentNumberGenerator numbers,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<StartAnnulmentCommand, Result<Guid>>
{
    /// <summary>
    /// The name of the act's file.
    /// </summary>
    private const string FileName = "Акт про анулювання.txt";

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(StartAnnulmentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await desk.FindPackageAsync(
            db.Documents
                .AsNoTracking()
                .Include(static d => d.OrganizationUnit)
                .Include(static d => d.Signers).ThenInclude(static s => s.User)
                .Include(static d => d.Signers).ThenInclude(static s => s.ActedBy)
                .Include(static d => d.Signatures).ThenInclude(static s => s.User)
                .Include(static d => d.Signatures).ThenInclude(static s => s.ActedForUser),
            request.DocumentId,
            cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var original = found.Value.Main;
        if (visibility.IsGuest || !await desk.MayManageAsync(original, cancellationToken))
        {
            return Error.Forbidden(Texts.T("Анулювати документ може лише його автор або той, хто керує документами."));
        }

        if (await rules.CheckDocumentAsync(original, cancellationToken) is { } refused)
        {
            return refused;
        }

        var parties = original.FindParties();
        if (await rules.CheckPartiesAsync(original, parties, cancellationToken) is { } unavailable)
        {
            return unavailable;
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Error.Validation(Texts.T("Укажіть причину анулювання."));
        }

        // The act takes the signature of the original, so a party with a certificate issued in the EU signs it the same way.
        if (invitations.CheckEuropean(parties.Any(static p => p.Invitee?.EuropeanIdentifier is not null), original.SignatureInternational) is { } european)
        {
            return european;
        }

        if (await invitations.CheckSendingAsync(parties.Count(static p => p.Invitee is not null), cancellationToken) is { } uninvited)
        {
            return uninvited;
        }

        if (submissions.Count(me, document: null, parties.Where(static p => p.IsPerson).Select(static p => p.UserId)) is { IsSuccess: false } tooOften)
        {
            return tooOften.Error;
        }

        return await StoreAsync(request, me, found.Value, parties, cancellationToken);
    }

    /// <summary>
    /// Builds the act and sends it: one stage, on which every party decides in any order, with the signature of the original
    /// as far as a text can have it.
    /// </summary>
    /// <param name="number">The registration number, if the act gets it now.</param>
    /// <param name="author">The author.</param>
    /// <param name="original">The original.</param>
    /// <param name="parties">Its parties.</param>
    /// <param name="reason">Why it is annulled.</param>
    /// <param name="file">The stored act.</param>
    /// <param name="flow">The flow of the type.</param>
    /// <param name="moment">The moment the act is made.</param>
    /// <returns>The act.</returns>
    private static Document Build(
        string? number,
        Guid author,
        Document original,
        IReadOnlyList<RouteParticipant> parties,
        string reason,
        StoredFile file,
        DocumentFlow flow,
        DateTimeOffset moment)
    {
        var act = new Document(number, AnnulmentStatement.TitleOf(original), null, BuiltInDocumentTypes.Act, author, original.OrganizationUnitId, file);
        act.MakeAnnulmentOf(original, reason);
        act.FollowType(flow);
        act.SetRoute([new RouteStage(parties)], moment);
        var international = original.SignatureInternational;
        var isKept = original.SignatureFormat != SignatureFormat.PAdES && SignatureChain.IsCumulative(original.SignatureFormat);
        var format = isKept ? original.SignatureFormat : SignatureChain.DefaultFormat(file.IsPdf, international);
        act.SetSignatureProfile(
            format,
            isKept ? original.SignaturePackaging : SignatureChain.DefaultPackaging,
            isKept ? original.SignatureLevel : SignatureChain.DefaultLevelOf(format),
            international);
        act.Submit(moment);
        return act;
    }

    /// <summary>
    /// Writes and stores the file of the act, then registers it; a file whose act was not saved is deleted.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="author">The author of the act.</param>
    /// <param name="original">The document with its annexes, as it was checked.</param>
    /// <param name="parties">Its parties.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The act, or the refusal.</returns>
    private async Task<Result<Guid>> StoreAsync(StartAnnulmentCommand request, Guid author, DocumentPackage original, IReadOnlyList<RouteParticipant> parties, CancellationToken cancellationToken)
    {
        // An organization may have switched the type off for its authors; the acts of annulment have it all the same.
        var type = await db.DocumentTypes.AsNoTracking().FirstAsync(static t => t.Id == BuiltInDocumentTypes.Act, cancellationToken);
        var flow = await types.GetFlowAsync(type, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var text = AnnulmentStatement.Write(organization.Require().Name, original, request.Reason, now);
        await using var content = new MemoryStream(text, writable: false);
        var contentType = DocumentFileRules.ResolveDocumentType(FileName) ?? throw new InvalidOperationException("The file of an act has no type.");
        var upload = new FileUpload(content, FileName, contentType, text.Length);

        var reserved = await files.ReserveAsync(author, upload, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        if (await scan.RefuseAsync(upload, "document", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        var blob = await storage.SaveAsync(content, DocumentFiles.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync<Guid>(async () =>
            {
                var file = new StoredFile(FileName, contentType, blob.Size, blob.Sha256, blob.StorageKey);
                return await RegisterAsync(number => Build(number, author, original.Main, parties, request.Reason, file, flow, now), type, original.Main, cancellationToken);
            });
            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            if (!saved)
            {
                await files.DeleteUnsavedAsync(blob.StorageKey);
            }
        }
    }

    /// <summary>
    /// Numbers the act and saves it with the mark on the original in one transaction; again when another request changed the
    /// original or took the number meanwhile, with everything checked anew.
    /// </summary>
    /// <param name="build">Builds the act with a number.</param>
    /// <param name="type">Its type.</param>
    /// <param name="described">The original as the act describes it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The act, or the refusal.</returns>
    private async Task<Result<Guid>> RegisterAsync(Func<string?, Document> build, DocumentType type, Document described, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            // Whoever is let in is found before the transaction, which holds the counter of the type.
            var again = false;
            await desk.AdmitSignersAsync(build(NumberTemplates.Counter), cancellationToken);
            try
            {
                return await ModelRules.InTransactionAsync<Result<Guid>>(
                    db,
                    async ct =>
                    {
                        if (again)
                        {
                            Forget();
                            var next = build(NumberTemplates.Counter);
                            if (await FindSavedAsync(next, ct) is { } saved)
                            {
                                return saved;
                            }

                            await desk.AdmitSignersAsync(next, ct);
                        }

                        again = true;
                        return await SaveAsync(build, type, described, ct);
                    },
                    cancellationToken);
            }
            catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
            {
                Forget();
            }
            catch (DbUpdateException exception) when (attempt < DocumentService.MaxSaveAttempts && DatabaseErrors.IsUniqueViolation(exception, DocumentConfiguration.NumberIndex))
            {
                Forget();
            }
        }
    }

    /// <summary>
    /// Finds the act an attempt before saved although its answer was lost with the connection: its file is this request's own.
    /// </summary>
    /// <param name="act">The act as it would be made again.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The saved act, or <see langword="null"/>.</returns>
    private Task<Guid?> FindSavedAsync(Document act, CancellationToken cancellationToken)
    {
        var originalId = act.AnnulsDocumentId;
        var key = act.File.StorageKey;
        return db.Documents.AsNoTracking()
            .Where(d => d.AnnulsDocumentId == originalId && d.File.StorageKey == key)
            .Select(static d => (Guid?)d.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Saves the act and the mark on the original, read again: two people may have begun at the same moment.
    /// </summary>
    /// <param name="build">Builds the act with a number.</param>
    /// <param name="type">Its type.</param>
    /// <param name="described">The original as the act describes it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The act, or the refusal.</returns>
    private async Task<Result<Guid>> SaveAsync(Func<string?, Document> build, DocumentType type, Document described, CancellationToken cancellationToken)
    {
        if (await packages.LoadAsync(db.Documents, described.Id, cancellationToken) is not { } original)
        {
            return DocumentService.NotFound();
        }

        if (await rules.CheckDocumentAsync(original.Main, cancellationToken) is { } refused)
        {
            return refused;
        }

        if (original.Main.RegistrationNumber != described.RegistrationNumber)
        {
            return Error.Conflict(Texts.T("Документ щойно змінили. Спробуйте ще раз."));
        }

        var number = type.NumberedAt == DocumentNumbering.OnRegistration ? null : await numbers.GetNextAsync(type, described.OrganizationUnit!.Code, cancellationToken);
        var act = build(number);
        original.Main.BeginAnnulment(act.Id, act.SubmittedAt!.Value);
        db.Documents.Add(act);
        audit.Add(AuditActions.DocumentCreated, nameof(Document), act.Id.ToString(), $"{act.NumberInTrail} «{act.Title}»");
        outcome.Record(AuditActions.DocumentAnnulmentStarted, original, act);
        await db.SaveChangesAsync(cancellationToken);
        return act.Id;
    }

    /// <summary>
    /// Forgets a save that failed: the act, the mark and their audit entries are made anew.
    /// </summary>
    private void Forget()
    {
        db.DiscardChanges();
        audit.Discard();
    }
}
