using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.CreateDocument;

/// <summary>
/// Validates the file, the unit and the route, stores the file and saves the document. A stored file is deleted
/// again when the document could not be saved.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="addressing">The steps addressed to positions and groups.</param>
/// <param name="conditions">The conditions of the stages.</param>
/// <param name="types">The types of documents.</param>
/// <param name="counterparties">The directory of counterparties.</param>
/// <param name="sources">Checks the template or the text the file is made of.</param>
/// <param name="submissions">How often documents may be sent.</param>
/// <param name="externalInvitations">Whether people without an account may be invited.</param>
/// <param name="files">The space of document files and what becomes of an unsaved one.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="scan">Looks for malware in the file.</param>
/// <param name="numbers">The registration number generator.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CreateDocumentHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentService desk,
    RouteAddressing addressing,
    RouteConditions conditions,
    DocumentTypeService types,
    CounterpartyDesk counterparties,
    DocumentSources sources,
    SubmissionLimits submissions,
    ExternalInvitations externalInvitations,
    DocumentFiles files,
    IFileStorage fileStorage,
    UploadScan scan,
    IDocumentNumberGenerator numbers,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<CreateDocumentCommand, Result<Guid>>
{
    /// <summary>
    /// How many times a document is registered again when another one took its number meanwhile.
    /// </summary>
    private const int RegistrationAttempts = 3;

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = request;
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var source = await sources.CheckNewAsync(command.Source, command.File is not null, command.Submit, command.DocumentTypeId, cancellationToken);
        if (!source.IsSuccess)
        {
            return source.Error;
        }

        // The number and the day of registration are written in a made file, and the document gets them only as it is saved:
        // until its own file is made it has one that says so.
        var upload = command.File ?? DocumentComposer.Placeholder(command.Title);
        var contentType = DocumentFileRules.ResolveDocumentType(upload.FileName);
        if (contentType is null)
        {
            return Error.Validation(Texts.T("Цей тип файлу не підтримується."));
        }

        if (upload.Length > DocumentFileRules.MaxDocumentSize)
        {
            return Error.Validation(Texts.T("Розмір файлу не може перевищувати {0} МБ.", DocumentFileRules.MaxDocumentSize / 1024 / 1024));
        }

        if (!await FileSignatures.MatchesAsync(upload.Content, upload.FileName, cancellationToken))
        {
            return FileSignatures.Mismatch(upload.FileName);
        }

        var allowedUnits = await desk.GetAuthorUnitsAsync(cancellationToken);
        if (allowedUnits.FirstOrDefault(u => u.Id == command.OrganizationUnitId) is not { } unit)
        {
            return Error.Validation(Texts.T("Оберіть підрозділ, до якого Ви належите."));
        }

        var type = await types.FindForDocumentAsync(command.DocumentTypeId, current: null, cancellationToken);
        if (!type.IsSuccess)
        {
            return type.Error;
        }

        if (await counterparties.CheckForDocumentAsync(command.CounterpartyIds ?? [], [], cancellationToken) is { } unknownCounterparty)
        {
            return unknownCounterparty;
        }

        var flow = await types.GetFlowAsync(type.Value, cancellationToken);

        // A mistake in the fields or the tags is told before the file is stored and the sending is counted.
        var filled = await DomainErrors.RunGuardedAsync(() =>
        {
            _ = DocumentFields.Read(type.Value.Fields, command.Fields ?? []);
            _ = DocumentTag.Read(command.Tags ?? []);
            return Task.FromResult(Result.Success());
        });
        if (!filled.IsSuccess)
        {
            return filled.Error;
        }

        var addressed = await addressing.DescribeAsync(command.Stages, cancellationToken);
        if (!addressed.IsSuccess)
        {
            return addressed.Error;
        }

        var prepared = await conditions.PrepareAsync(addressed.Value, document: null, type.Value, command.Fields ?? [], command.OrganizationUnitId, command.Submit, cancellationToken);
        if (!prepared.IsSuccess)
        {
            return prepared.Error;
        }

        command = command with { Stages = prepared.Value.Stages };
        var route = command.Stages.SelectMany(static s => s.Participants).ToList();
        if (await desk.CheckParticipantsAsync(route, command.OrganizationUnitId, cancellationToken) is { } invalidRoute)
        {
            return invalidRoute;
        }

        if (externalInvitations.CheckEuropean(route.Exists(static p => p.Invitee?.EuropeanIdentifier is not null), command.Signature.International == true) is { } european)
        {
            return european;
        }

        var invited = route.Count(static p => p.Invitee is not null);
        if ((command.Submit ? await externalInvitations.CheckSendingAsync(invited, cancellationToken) : externalInvitations.CheckInviting(invited)) is { } uninvited)
        {
            return uninvited;
        }

        // A new document sent at once asks its participants like one sent again (review R4-C04). Whoever used up a budget
        // is told before the file takes room or is scanned; the sending itself is counted only once nothing of the file
        // refuses the save any more (review R2-D04: a save refused for its file is no sending).
        var sends = command.Submit && route.Count > 0;
        List<Guid> asked = sends ? [.. prepared.Value.Decision.Participants.Where(static p => p.IsPerson).Select(static p => p.UserId)] : [];
        if (sends && submissions.Check(me, document: null, asked) is { IsSuccess: false } tooOften)
        {
            return tooOften.Error;
        }

        // The space of the file is held until the document is saved (audit RATE-01).
        var reserved = await files.ReserveAsync(me, upload, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        if (await scan.RefuseAsync(upload, "document", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        // Counted before the file is stored: a sending refused after all (another request of the person took the last place
        // meanwhile) leaves no file behind.
        if (sends && submissions.Count(me, document: null, asked) is { IsSuccess: false } tooMany)
        {
            return tooMany.Error;
        }

        var blob = await fileStorage.SaveAsync(upload.Content, DocumentFiles.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync<Guid>(async () =>
            {
                var file = new StoredFile(upload.FileName, contentType, blob.Size, blob.Sha256, blob.StorageKey);
                return await RegisterAsync(number => Build(command, prepared.Value.Decision, number, me, file, type.Value, source.Value, flow), type.Value, unit.Code, cancellationToken);
            });

            saved = result.IsSuccess;

            return result;
        }
        finally
        {
            // A failure after the commit (an interceptor of the save) leaves a document that needs its file.
            if (!saved)
            {
                await files.DeleteUnsavedAsync(blob.StorageKey);
            }
        }
    }

    /// <summary>
    /// Gives the document a number and saves it in one transaction, so a refused document leaves no gap in the numbers of its
    /// type; again when another document took the number meanwhile. A type numbered at its registration gives none yet.
    /// </summary>
    /// <param name="build">Builds the document with a number.</param>
    /// <param name="type">The type.</param>
    /// <param name="unitCode">The code of the document's unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the document.</returns>
    private async Task<Guid> RegisterAsync(Func<string?, Document> build, DocumentType type, string unitCode, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            // Whoever is let in is found before the transaction, which holds the counter of the type: another organization's
            // database may answer slowly. The same document without a number meets every other rule here too.
            var again = false;
            await desk.AdmitSignersAsync(build(NumberTemplates.Counter), cancellationToken);
            try
            {
                return await ModelRules.InTransactionAsync(
                    db,
                    async ct =>
                    {
                        // The connection failed and the strategy runs the body again: nothing of the time before counts.
                        if (again)
                        {
                            Forget();
                            await desk.AdmitSignersAsync(build(NumberTemplates.Counter), ct);
                        }

                        again = true;
                        var document = build(type.NumberedAt == DocumentNumbering.OnRegistration ? null : await numbers.GetNextAsync(type, unitCode, ct));
                        _ = await addressing.OpenAsync(new DocumentPackage(document, []), timeProvider.GetUtcNow(), ct);
                        db.Documents.Add(document);
                        audit.Add(AuditActions.DocumentCreated, nameof(Document), document.Id.ToString(), $"{document.NumberInTrail} «{document.Title}»{SkippedStageText.InTrail(document.ConditionalStages)}");
                        await db.SaveChangesAsync(ct);
                        return document.Id;
                    },
                    (id, ct) => db.Documents.AnyAsync(d => d.Id == id, ct),
                    cancellationToken);
            }
            catch (DbUpdateException exception) when (attempt < RegistrationAttempts && DatabaseErrors.IsUniqueViolation(exception, DocumentConfiguration.NumberIndex))
            {
                Forget();
            }
        }
    }

    /// <summary>
    /// Forgets a registration that failed: the document and its audit entry are made anew.
    /// </summary>
    private void Forget()
    {
        db.DiscardChanges();
        audit.Discard();
    }

    /// <summary>
    /// Builds the document of the request.
    /// </summary>
    /// <param name="command">The request.</param>
    /// <param name="decision">Which stages the document goes along when it is sent.</param>
    /// <param name="number">The registration number, if the document gets it now.</param>
    /// <param name="author">The author.</param>
    /// <param name="file">The stored file.</param>
    /// <param name="type">The type.</param>
    /// <param name="source">What the cabinet makes the file of.</param>
    /// <param name="flow">The flow of the type.</param>
    /// <returns>The document, sent when the request asks for it.</returns>
    private Document Build(CreateDocumentCommand command, RouteDecision decision, string? number, Guid author, StoredFile file, DocumentType type, DocumentSource source, DocumentFlow flow)
    {
        var document = new Document(number, command.Title, command.Description, type.Id, author, command.OrganizationUnitId, file);
        document.FillIn(DocumentFields.Read(type.Fields, command.Fields ?? []), command.Tags ?? []);
        document.SetCounterparties(command.CounterpartyIds ?? []);
        document.MakeFrom(source);
        document.FollowType(flow);
        document.SetRoute(command.Stages, timeProvider.GetUtcNow());
        var international = command.Signature.International == true;
        var format = command.Signature.Format ?? SignatureChain.DefaultFormat(file.IsPdf, international);
        document.SetSignatureProfile(
            format,
            command.Signature.Packaging ?? SignatureChain.DefaultPackaging,
            command.Signature.Level ?? SignatureChain.DefaultLevelOf(format),
            international);
        if (command.Submit)
        {
            var now = timeProvider.GetUtcNow();
            _ = document.Decide(decision, now);
            document.Submit(now);
        }

        return document;
    }
}
