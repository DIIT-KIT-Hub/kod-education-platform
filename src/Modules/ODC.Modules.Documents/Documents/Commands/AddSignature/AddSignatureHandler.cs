using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.AddSignature;

/// <summary>
/// Verifies the signature on the server, stores it and tells the next signers or the author. What needs nothing but the
/// document comes first — who signs, their turn, the format, the taxpayer number —; then the signature waits for a turn
/// of the server's lane (<see cref="DocumentSignatureChecks"/>), and only then is anything read. The signature stands for
/// the file it was verified against: the digest of that file goes with it into <see cref="Document.AddSignature"/>, which
/// refuses it once the document has another one, and everything that may have changed meanwhile is decided again on the
/// document as it is.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="files">What becomes of an unsaved signature file.</param>
/// <param name="scan">Looks for malware in the signature file.</param>
/// <param name="verifier">Verifies the signature file against the document.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="acting">Whose step the person signs: the key, the certificate and the number are always their own.</param>
/// <param name="addressing">Finds the people of the steps the route reaches.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="packages">Reads the document with the rest of its package, whose route goes on with all of them.</param>
/// <param name="checks">The server's lane of the signatures.</param>
/// <param name="taxNumbers">The taxpayer number the signer signs under (confirmed by this account).</param>
/// <param name="registration">Saves the signature and registers the document whose route it ends.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AddSignatureHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    IFileStorage fileStorage,
    DocumentFiles files,
    UploadScan scan,
    ISignatureVerifier verifier,
    DocumentService desk,
    RouteActing acting,
    RouteAddressing addressing,
    IAuditLogger audit,
    DocumentPackages packages,
    DocumentSignatureChecks checks,
    SignerTaxNumbers taxNumbers,
    RegistrationCompletion registration,
    TimeProvider timeProvider) : IRequestHandler<AddSignatureCommand, Result<Guid>>
{
    /// <summary>
    /// The error code of a signature of a file the document no longer has.
    /// </summary>
    public const string DocumentChangedCode = "document_changed";

    /// <summary>
    /// Allowed clock skew between the signer's browser and the server.
    /// </summary>
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(AddSignatureCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = request;
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!currentUser.Has(Permissions.Documents.Sign))
        {
            return DocumentService.CannotSign();
        }

        if (command.Signature.Length is <= 0 or > DocumentFileRules.MaxSignatureSize)
        {
            return Error.Validation(Texts.T("Файл підпису порожній або завеликий. Підпишіть ще раз."));
        }

        var package = await LoadAsync(command.DocumentId, cancellationToken);
        var document = package?.Documents.FirstOrDefault(d => d.Id == command.DocumentId);

        // Someone who cannot see the document learns nothing of it, not even that it exists: a signer who left the
        // organization and came back as a guest no longer sees the route they were on as a member (review R7-N02).
        if (package is null || document is null || !await desk.IsVisibleAsync(document.Id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (await acting.FindAsync(document, me, ParticipantRole.Sign, cancellationToken) is not { } step)
        {
            return document.AnnulledAt is null
                ? Error.Conflict(Texts.T("Документ зараз не очікує Вашого підпису."))
                : Error.Conflict(Texts.T("Документ анульовано за згодою сторін, тому підписати його не можна."));
        }

        // A signature in another format, packaging or level is refused before anything is read or verified.
        if (!document.IsSignedWith(command.Format, command.Packaging, command.Level))
        {
            return Error.Validation(Texts.T("Підпишіть документ у форматі, з розміщенням і рівнем підпису, які задав автор маршруту."));
        }

        // Another signer holds the turn: their signature comes first, and this one would be made on an older version.
        if (await desk.CheckTurnAsync(document, me, timeProvider.GetUtcNow(), cancellationToken) is { } taken)
        {
            return taken;
        }

        if (!await db.Members.AnyAsync(m => m.Id == me, cancellationToken))
        {
            return DocumentService.CannotSign();
        }

        // The number must be bound to this account by a signature of the cabinet's challenge (review R2-V01): a document
        // signature never binds it, so a signature the owner made elsewhere cannot hand their number to another account.
        var taxNumber = await taxNumbers.RequireConfirmedAsync(me, cancellationToken);
        if (!taxNumber.IsSuccess)
        {
            return taxNumber.Error;
        }

        // Before the lane: a slow scanner keeps no turn of the signatures.
        if (await scan.RefuseAsync(command.Signature, "signature", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        // A bounded number of signatures is held in memory and verified at once: the others wait here, with nothing read.
        using var turn = await checks.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return new Error(SigningLane.BusyCode, Texts.T("Сервер зараз перевіряє багато підписів. Спробуйте підписати трохи пізніше."), ErrorType.Unavailable);
        }

        // The file the signature is verified against: the document may get another one while the check runs.
        var signedFile = document.File;
        var international = document.SignatureInternational;

        // The new file must be the previous version plus exactly one signature (the chain rules themselves are
        // enforced by Document.AddSignature, again after any reload).
        ReadOnlyMemory<byte>? previous = null;
        if (command.BaseSignatureId is { } baseId && SignatureChain.IsCumulative(command.Format))
        {
            if (document.Signatures.FirstOrDefault(s => s.Id == baseId) is not { } basis)
            {
                return Error.Conflict(Texts.T("Поки Ви підписували, документ підписав інший підписант. Підпишіть останню версію ще раз."));
            }

            previous = await ReadAsync(basis.File, cancellationToken);
        }

        var signed = new byte[command.Signature.Length];
        await command.Signature.Content.ReadExactlyAsync(signed, cancellationToken);
        var now = timeProvider.GetUtcNow();

        // A signature is made within the signing turn, so the time it names (the signer's clock, unless a trusted
        // time-stamp gives it) may lie no further back than the turn, whatever the time since the submission (C1).
        var earliest = now - SignatureChain.TurnDuration;
        if (document.SubmittedAt is { } submitted && submitted > earliest)
        {
            earliest = submitted;
        }

        var verified = await verifier.VerifyAsync(
            new SignatureEvidence(
                command.Format,
                await ReadAsync(signedFile, cancellationToken),
                signed,
                previous,
                earliest - AllowedClockSkew,
                now + AllowedClockSkew,
                now,
                taxNumber.Value,
                Level: document.SignatureLevel,
                International: international),
            cancellationToken);
        if (!verified.IsSuccess)
        {
            return verified.Error;
        }

        var (certificate, signedAt, check, level) = verified.Value;
        await using var content = new MemoryStream(signed, writable: false);
        var blob = await fileStorage.SaveAsync(content, "signatures", DocumentFileRules.MaxSignatureSize, cancellationToken);
        var contentType = DocumentService.GetSignatureContentType(command.Format);

        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync<Guid>(async () =>
            {
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        var file = new StoredFile(SignedFileName.For(signedFile.FileName, command.Format), contentType, blob.Size, blob.Sha256, blob.StorageKey);
                        var signature = document.AddSignature(me, command.Format, command.Packaging, level, command.KeyMedia, file, certificate, signedAt, now, command.BaseSignatureId, check, signedFile.Sha256, step.ActedFor);
                        package.AfterSignature(me, now, step.ActedFor);
                        await acting.TellSubstitutesAsync(package, me, step, cancellationToken);
                        _ = await addressing.OpenAsync(package, now, cancellationToken);
                        packages.Record(AuditActions.DocumentSigned, package, document, step.Describe($"{document.NumberInTrail}: {command.Format} {level}, {certificate.IssuerName}, № {certificate.SerialNumber}, {check}"));
                        await registration.SaveAsync(package, cancellationToken);
                        return signature.Id;
                    }
                    catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
                    {
                        // Another signer of a parallel route (or the author) saved the document first. An independent
                        // (XAdES) signature is still valid and is attached again; a cumulative one was made on a
                        // version that is no longer the newest, and AddSignature asks to sign the newest one instead.
                        db.DiscardChanges();
                        audit.Discard();
                        package = await LoadAsync(command.DocumentId, cancellationToken);
                        document = package?.Documents.FirstOrDefault(d => d.Id == command.DocumentId);
                        if (package is null || document is null)
                        {
                            return DocumentService.NotFound();
                        }
                    }

                    if (await CheckAgainAsync(document, me, taxNumber.Value, signedFile, cancellationToken) is { } refusal)
                    {
                        return refusal;
                    }

                    // The author may have sent it anew for recipients in the EU: the algorithm was not asked for that.
                    if (document.SignatureInternational && !international)
                    {
                        return Error.Conflict(Texts.T("Поки Ви підписували, автор змінив вимоги до підпису. Підпишіть ще раз."), DocumentChangedCode);
                    }

                    // The absence may have ended, or the absent signer come to the document themselves.
                    if (await acting.FindAsync(document, me, ParticipantRole.Sign, cancellationToken) is not { } again)
                    {
                        return Error.Conflict(Texts.T("Документ зараз не очікує Вашого підпису."));
                    }

                    step = again;
                }
            });

            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            // A refused save, and one an exception ended too, leaves no file behind (audit OBJ-10).
            if (!saved)
            {
                await files.DeleteUnsavedAsync(blob.StorageKey);
            }
        }
    }

    /// <summary>
    /// Loads the whole package of the document with the routes and signatures.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The package, or <see langword="null"/>.</returns>
    private Task<DocumentPackage?> LoadAsync(Guid id, CancellationToken cancellationToken)
        => packages.LoadAsync(db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures), id, cancellationToken);

    /// <summary>
    /// Decides again, on the document read anew, what was decided before the check: the document changed while the
    /// signature was being verified, and with it may have gone the signer's sight of it, their account's confirmed
    /// number or the very file they signed (the route, the turn and the version are <see cref="Document.AddSignature"/>'s
    /// own rules).
    /// </summary>
    /// <param name="document">The document as it is now.</param>
    /// <param name="me">The signer.</param>
    /// <param name="taxNumber">The number the signature was verified under.</param>
    /// <param name="signedFile">The file it was verified against.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> CheckAgainAsync(Document document, Guid me, string taxNumber, StoredFile signedFile, CancellationToken cancellationToken)
    {
        if (!await desk.IsVisibleAsync(document.Id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (!await db.Members.AnyAsync(m => m.Id == me, cancellationToken))
        {
            return DocumentService.CannotSign();
        }

        var number = await taxNumbers.RequireConfirmedAsync(me, cancellationToken);
        if (!number.IsSuccess)
        {
            return number.Error;
        }

        if (!string.Equals(number.Value, taxNumber, StringComparison.Ordinal))
        {
            return Error.Conflict(Texts.T("Поки Ви підписували, Ваш РНОКПП у кабінеті змінили. Підпишіть ще раз."));
        }

        return document.IsFile(signedFile.Sha256) ? null : Error.Conflict(Document.FileChangedMessage(), DocumentChangedCode);
    }

    /// <summary>
    /// Reads a stored file whole (a document or a signature file: both have a size limit) into a buffer of exactly its
    /// size.
    /// </summary>
    /// <param name="file">The stored file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes.</returns>
    private async Task<byte[]> ReadAsync(StoredFile file, CancellationToken cancellationToken)
    {
        await using var stream = await fileStorage.OpenReadAsync(file.StorageKey, cancellationToken);
        var bytes = new byte[file.Size];
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        return bytes;
    }
}
