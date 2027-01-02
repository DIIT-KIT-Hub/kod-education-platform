using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Registration.Services;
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

namespace ODC.Modules.Documents.Documents.Commands.UpdateDocument;

/// <summary>
/// Validates the change, saves it and deletes the files nobody references any more — only after the database agreed. The
/// annexes of the document follow its unit, route and signature, and are sent with it.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="addressing">The steps addressed to positions and groups.</param>
/// <param name="conditions">The conditions of the stages.</param>
/// <param name="types">The types of documents.</param>
/// <param name="counterparties">The directory of counterparties.</param>
/// <param name="sources">Checks the template or the text the file is made of.</param>
/// <param name="files">The space of document files and what becomes of an unsaved one.</param>
/// <param name="submissions">How often documents may be sent.</param>
/// <param name="externalInvitations">Whether people without an account may be invited.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="scan">Looks for malware in a new file.</param>
/// <param name="packages">Records the change on every document.</param>
/// <param name="registration">Saves the change and gives the document the number it is due.</param>
/// <param name="seals">Whether the document moves to another organization, whose seal is another one.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class UpdateDocumentHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentService desk,
    RouteAddressing addressing,
    RouteConditions conditions,
    DocumentTypeService types,
    CounterpartyDesk counterparties,
    DocumentSources sources,
    DocumentFiles files,
    SubmissionLimits submissions,
    ExternalInvitations externalInvitations,
    IFileStorage fileStorage,
    UploadScan scan,
    DocumentPackages packages,
    RegistrationCompletion registration,
    SealKeepers seals,
    TimeProvider timeProvider) : IRequestHandler<UpdateDocumentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = request;
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await desk.FindPackageAsync(
            db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures).Include(static d => d.AnnulledSignatures).Include(static d => d.SentVersion).Include(static d => d.Tags).Include(static d => d.Counterparties),
            command.Id,
            cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        var document = package.Main;
        if (document.AuthorId != me)
        {
            return Error.Forbidden(Texts.T("Змінювати документ може лише його автор."));
        }

        // A form opened before somebody saved the document in another window would write the former text and route back; the
        // annexes go with a document that is sent, so they are what the author was shown too.
        if (document.Revision != command.Revision || (command.Submit && !package.IsAt(command.Revision, command.AnnexRevisions ?? [])))
        {
            return Error.Concurrency();
        }

        // A signer is shown the file they sign: it is not replaced while one of them holds the turn.
        if (command.File is not null && await desk.CheckNobodySignsAsync(document, me, timeProvider.GetUtcNow(), cancellationToken) is { } signing)
        {
            return signing;
        }

        // The current unit stays allowed even if the author's positions changed since the document was created.
        if (command.OrganizationUnitId != document.OrganizationUnitId)
        {
            var allowedUnits = await desk.GetAuthorUnitsAsync(cancellationToken);
            if (!allowedUnits.Any(u => u.Id == command.OrganizationUnitId))
            {
                return Error.Validation(Texts.T("Оберіть підрозділ, до якого Ви належите."));
            }
        }

        // The type the document has stays allowed even if it is offered no more; its fields are checked as they are defined now.
        var type = await types.FindForDocumentAsync(command.DocumentTypeId, document.DocumentTypeId, cancellationToken);
        if (!type.IsSuccess)
        {
            return type.Error;
        }

        // A document whose file the cabinet makes keeps its template or text unless the request brings something else.
        var source = await sources.CheckChangeAsync(command.Source, command.File is not null, command.Submit, command.DocumentTypeId, document, cancellationToken);
        if (!source.IsSuccess)
        {
            return source.Error;
        }

        var flow = await types.GetFlowAsync(type.Value, cancellationToken);

        // One the document names already stays allowed even if it is offered no more.
        if (await counterparties.CheckForDocumentAsync(command.CounterpartyIds ?? [], [.. document.Counterparties.Select(static c => c.CounterpartyId)], cancellationToken) is { } unknownCounterparty)
        {
            return unknownCounterparty;
        }

        var addressed = await addressing.DescribeAsync(command.Stages, cancellationToken);
        if (!addressed.IsSuccess)
        {
            return addressed.Error;
        }

        var prepared = await conditions.PrepareAsync(addressed.Value, document, type.Value, command.Fields ?? [], command.OrganizationUnitId, command.Submit, cancellationToken);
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

        if (command.Submit && !route.Exists(static p => RouteRules.IsBlocking(p.Role)))
        {
            return Error.Validation(RouteRules.NobodyActsMessage());
        }

        // A choice left out keeps the one the document has.
        if (externalInvitations.CheckEuropean(route.Exists(static p => p.Invitee?.EuropeanIdentifier is not null), command.Signature.International ?? document.SignatureInternational) is { } european)
        {
            return european;
        }

        var invited = route.Count(static p => p.Invitee is not null);
        if ((command.Submit ? await externalInvitations.CheckSendingAsync(invited, cancellationToken) : externalInvitations.CheckInviting(invited)) is { } uninvited)
        {
            return uninvited;
        }

        // Whoever used up a budget of sending is told before any work on the file; the sending itself is counted only once
        // the file passed its checks (review R2-D04: a save refused for its file is no sending).
        List<Guid> asked = command.Submit ? [.. prepared.Value.Decision.Participants.Where(static p => p.IsPerson).Select(static p => p.UserId)] : [];
        if (command.Submit && submissions.Check(me, document.Id, asked) is { IsSuccess: false } tooOften)
        {
            return tooOften;
        }

        // The space of a new file is held until the document is saved (audit RATE-01).
        var reserved = await files.ReserveAsync(me, command.File, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        StoredFile? newFile = null;
        (FileUpload Upload, string ContentType)? accepted = null;
        if (command.File is { } upload)
        {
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

            if (await scan.RefuseAsync(upload, "document", AuditTrail.Organization, cancellationToken) is { } refused)
            {
                return refused;
            }

            accepted = (upload, contentType);
        }

        // Nothing of the file refuses the save any more: the sending is counted, before the file is stored, so a sending
        // refused after all (another request of the person took the last place meanwhile) leaves no file behind.
        if (command.Submit && submissions.Count(me, document.Id, asked) is { IsSuccess: false } tooMany)
        {
            return tooMany;
        }

        if (accepted is { } checkedFile)
        {
            var blob = await fileStorage.SaveAsync(checkedFile.Upload.Content, DocumentFiles.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
            newFile = new StoredFile(checkedFile.Upload.FileName, checkedFile.ContentType, blob.Size, blob.Sha256, blob.StorageKey);
        }

        // The seal of the former organization says nothing for another one the document is filed under now.
        var changesOrganization = await seals.AreApartAsync(document.OrganizationUnitId, command.OrganizationUnitId, cancellationToken);
        var previousFile = document.File;
        string[] previousKeys = document.SentVersion is { } sentVersion ? [previousFile.StorageKey, sentVersion.File.StorageKey] : [previousFile.StorageKey];
        List<(Document Annex, string SentFile)> sentAnnexes = [.. package.Annexes.Where(static a => a.SentVersion is not null).Select(static a => (a, a.SentVersion!.File.StorageKey))];
        var removed = new List<DocumentSignature>();
        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync(async () =>
            {
                // Signatures that stop counting are kept as annulled with the file they were made on.
                var now = timeProvider.GetUtcNow();
                document.Revise();
                document.UpdateDetails(command.Title, command.Description, command.DocumentTypeId, command.OrganizationUnitId);
                document.FillIn(DocumentFields.Read(type.Value.Fields, command.Fields ?? []), command.Tags ?? []);
                document.SetCounterparties(command.CounterpartyIds ?? []);
                document.MakeFrom(source.Value);
                document.FollowType(flow);
                List<DocumentSignature> offRoute = [.. document.SetRoute(command.Stages, now)];
                if (command.Submit)
                {
                    offRoute.AddRange(document.Decide(prepared.Value.Decision, now));
                }

                document.Annul(offRoute, previousFile, AnnulmentReason.RouteChanged, now);
                removed.AddRange(offRoute);
                if (changesOrganization)
                {
                    var foreign = document.RemoveSeals();
                    document.Annul(foreign, previousFile, AnnulmentReason.RouteChanged, now);
                    removed.AddRange(foreign);
                }

                if (newFile is not null)
                {
                    var replaced = document.ReplaceFile(newFile, me, now);
                    document.Annul(replaced, previousFile, AnnulmentReason.FileReplaced, now);
                    removed.AddRange(replaced);
                }

                var reformatted = document.ChooseSignature(command.Signature.Format, command.Signature.Packaging, command.Signature.Level, command.Signature.International);
                document.Annul(reformatted, previousFile, AnnulmentReason.FormatChanged, now);
                removed.AddRange(reformatted);
                package.FollowMain(now);
                foreach (var annex in changesOrganization ? package.Annexes : [])
                {
                    annex.Annul(annex.RemoveSeals(), annex.File, AnnulmentReason.RouteChanged, now);
                }

                var details = newFile is null
                    ? $"{document.NumberInTrail} «{document.Title}»"
                    : $"{document.NumberInTrail} «{document.Title}»: новий файл {newFile.FileName}";
                if (removed.Count > 0)
                {
                    details += $", анульовано підписів: {removed.Count}";
                }

                packages.Record(AuditActions.DocumentUpdated, package, document, details);
                if (command.Submit)
                {
                    package.Submit(timeProvider.GetUtcNow());
                    packages.Record(AuditActions.DocumentSubmitted, package);
                }

                // Only who was newly put on the route (or whose admission stands) is let in: saving a draft that still
                // names a person who left brings them back to nothing (review R2-Q02).
                await desk.AdmitSignersAsync(document, cancellationToken);
                _ = await addressing.OpenAsync(package, timeProvider.GetUtcNow(), cancellationToken);
                await registration.SaveAsync(package, cancellationToken);
                return Result.Success();
            });

            // Only a file nothing refers to any more is deleted (a previous file nobody signed, nor is still shown to the
            // signers), after the database agreed.
            saved = result.IsSuccess;
            if (saved)
            {
                await files.DeleteUnusedAsync(document, previousKeys);
                foreach (var (annex, sentFile) in sentAnnexes)
                {
                    await files.DeleteUnusedAsync(annex, [sentFile]);
                }
            }

            return result;
        }
        finally
        {
            // A refused save, and one an exception ended too, leaves no file behind (audit OBJ-10).
            if (!saved && newFile is not null)
            {
                await files.DeleteUnsavedAsync(newFile.StorageKey);
            }
        }
    }
}
