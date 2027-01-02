using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Packages.Services;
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
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.AddExternalSignature;

/// <summary>
/// Handles <see cref="AddExternalSignatureCommand"/>: the path of a member's signature
/// (<see cref="AddSignatureHandler"/>) with another rule of who signs — the certificate carries the numbers the author named
/// and is the very one the person proved who they are with.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Checks the invitation.</param>
/// <param name="fileStorage">The private files.</param>
/// <param name="files">Removes the file of a signature that was not saved.</param>
/// <param name="scan">Scans the signature.</param>
/// <param name="verifier">Verifies the signature.</param>
/// <param name="europeanVerifier">Verifies one made with a certificate issued in the EU, in a program of the person's own.</param>
/// <param name="invitations">Says whether such a person may still sign.</param>
/// <param name="checks">The server's lane of the signatures.</param>
/// <param name="addressing">Finds who holds the places of the stage that opens.</param>
/// <param name="packages">Writes the audit entry.</param>
/// <param name="registration">Saves the signature; a document whose route it ends gets the number it waited for, and an act of annulment annuls its document.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class AddExternalSignatureHandler(
    OrganizationDbContext db,
    ExternalDesk desk,
    IFileStorage fileStorage,
    DocumentFiles files,
    UploadScan scan,
    ISignatureVerifier verifier,
    IEuropeanSignatureVerifier europeanVerifier,
    ExternalInvitations invitations,
    DocumentSignatureChecks checks,
    RouteAddressing addressing,
    DocumentPackages packages,
    RegistrationCompletion registration,
    IAuditLogger audit,
    TimeProvider time) : IRequestHandler<AddExternalSignatureCommand, Result<Guid>>
{
    /// <summary>
    /// How far the signer's clock may differ from the server's.
    /// </summary>
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(AddExternalSignatureCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Signature.Length is <= 0 or > DocumentFileRules.MaxSignatureSize)
        {
            return Error.Validation(Texts.T("Файл підпису порожній або завеликий. Підпишіть ще раз."));
        }

        var found = await desk.FindAsync(proven: true, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var invited = found.Value;
        var document = invited.Document;
        if (ExternalSigningRules.Refuse(document, invited.Signer.Id, time.GetUtcNow()) is { } refused)
        {
            return refused;
        }

        var european = invited.Signer.IsEuropean;
        if (invitations.CheckEuropean(european, document.SignatureInternational) is { } off)
        {
            return off;
        }

        if (!european && request.KeyMedia == KeyMediaType.External)
        {
            return Error.Validation(Texts.T("Підпишіть документ на цій сторінці: файл, підписаний в іншій програмі, приймається лише від підписанта із сертифікатом, виданим у ЄС."));
        }

        if (!document.IsSignedWith(request.Format, request.Packaging, request.Level))
        {
            return Error.Validation(Texts.T("Підпишіть документ у форматі, з розміщенням і рівнем підпису, які задав автор маршруту."));
        }

        if (await scan.RefuseAsync(request.Signature, "signature", AuditTrail.Organization, cancellationToken) is { } infected)
        {
            return infected;
        }

        // A bounded number of signatures is held in memory and verified at once: the others wait here, with nothing read.
        using var turn = await checks.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return new Error(SigningLane.BusyCode, Texts.T("Сервер зараз перевіряє багато підписів. Спробуйте підписати трохи пізніше."), ErrorType.Unavailable);
        }

        ReadOnlyMemory<byte>? previous = null;
        if (request.BaseSignatureId is { } baseId && SignatureChain.IsCumulative(request.Format))
        {
            if (document.Signatures.FirstOrDefault(s => s.Id == baseId) is not { } basis)
            {
                return Error.Conflict(Texts.T("Поки Ви підписували, документ підписав інший підписант. Підпишіть останню версію ще раз."));
            }

            previous = await ReadAsync(basis.File, cancellationToken);
        }

        // The document may get another file while the check runs.
        var signedFile = document.File;
        var international = document.SignatureInternational;
        var signed = new byte[request.Signature.Length];
        await request.Signature.Content.ReadExactlyAsync(signed, cancellationToken);
        var now = time.GetUtcNow();
        var earliest = now - SignatureChain.TurnDuration;
        if (document.SubmittedAt is { } submitted && submitted > earliest)
        {
            earliest = submitted;
        }

        // Whoever signs in a program of their own takes the file away: the time of such a signature is bounded by the sending
        // alone, and the page keeps the turn meanwhile.
        if (european && document.SubmittedAt is { } sent)
        {
            earliest = sent;
        }

        var evidence = new SignatureEvidence(
            request.Format,
            await ReadAsync(signedFile, cancellationToken),
            signed,
            previous,
            earliest - AllowedClockSkew,
            now + AllowedClockSkew,
            now,
            string.Empty,
            Level: document.SignatureLevel,
            International: international,
            Invited: ExpectedOf(invited));
        string? conclusion = null;
        Result<VerifiedSignature> verified;
        if (european)
        {
            var abroad = await europeanVerifier.VerifyAsync(evidence, cancellationToken);
            verified = abroad.IsSuccess ? abroad.Value.Signature : abroad.Error;
            conclusion = abroad.IsSuccess ? abroad.Value.Describe() : null;
        }
        else
        {
            verified = await verifier.VerifyAsync(evidence, cancellationToken);
        }

        if (!verified.IsSuccess)
        {
            return verified.Error;
        }

        await using var content = new MemoryStream(signed, writable: false);
        var blob = await fileStorage.SaveAsync(content, DocumentFiles.SignatureCategory, DocumentFileRules.MaxSignatureSize, cancellationToken);
        var saved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync<Guid>(async () =>
            {
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        return await AttachAsync(invited, request, verified.Value, conclusion, signedFile, blob, now, cancellationToken);
                    }
                    catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
                    {
                        // Another signer of the stage, or the author, saved the document first: everything is asked again.
                        db.DiscardChanges();
                        audit.Discard();
                    }

                    var again = await desk.FindAsync(proven: true, cancellationToken);
                    if (!again.IsSuccess)
                    {
                        return again.Error;
                    }

                    invited = again.Value;
                    if (CheckAgain(invited, signedFile, international, verified.Value.Certificate) is { } changed)
                    {
                        return changed;
                    }
                }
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
    /// Whose key the signature must be made with.
    /// </summary>
    /// <param name="invited">The invitation.</param>
    /// <returns>The numbers and the certificate of the proof (an empty serial number, which none has, without one).</returns>
    private static ExpectedSigner ExpectedOf(ExternalCase invited)
        => invited.Signer.IsEuropean
            ? new ExpectedSigner(null, null, EuropeanIdentifier: invited.Signer.EuropeanIdentifier)
            : new ExpectedSigner(invited.Signer.TaxNumber, invited.Signer.Edrpou, invited.Invitation.CertificateIssuer, invited.Invitation.CertificateSerialNumber ?? string.Empty);

    /// <summary>
    /// What a change made meanwhile means for the verified signature.
    /// </summary>
    /// <param name="invited">The invitation, read again.</param>
    /// <param name="signedFile">The file it was verified against.</param>
    /// <param name="international">Whether an algorithm read in the EU was asked for then.</param>
    /// <param name="certificate">The certificate of the signature.</param>
    /// <returns>The refusal, or <see langword="null"/> when it still stands.</returns>
    private static Error? CheckAgain(ExternalCase invited, StoredFile signedFile, bool international, SignerCertificate certificate)
    {
        var document = invited.Document;

        // A certificate issued in the EU need not be the one of the proof: its identifier, which the signature was verified
        // by, names the person.
        var isProven = invited.Signer.IsEuropean || invited.Invitation.IsProvenWith(certificate.IssuerName, certificate.SerialNumber);
        if (!document.IsAwaiting(invited.Signer.Id, ParticipantRole.Sign) || !isProven)
        {
            return Error.Conflict(Texts.T("Документ зараз не очікує Вашого підпису."));
        }

        if (!document.IsFile(signedFile.Sha256))
        {
            return Error.Conflict(Document.FileChangedMessage(), AddSignatureHandler.DocumentChangedCode);
        }

        return document.SignatureInternational && !international
            ? Error.Conflict(Texts.T("Поки Ви підписували, автор змінив вимоги до підпису. Підпишіть ще раз."), AddSignatureHandler.DocumentChangedCode)
            : null;
    }

    /// <summary>
    /// Attaches the verified signature and ends the invitation, in one save.
    /// </summary>
    /// <param name="invited">The invitation.</param>
    /// <param name="request">What the browser said of the signature.</param>
    /// <param name="verified">What the server found in it.</param>
    /// <param name="conclusion">What the European validation tool concluded, for a certificate issued in the EU.</param>
    /// <param name="signedFile">The file it was verified against.</param>
    /// <param name="blob">The stored signature.</param>
    /// <param name="now">The moment of the submission.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the signature.</returns>
    private async Task<Guid> AttachAsync(ExternalCase invited, AddExternalSignatureCommand request, VerifiedSignature verified, string? conclusion, StoredFile signedFile, StoredBlob blob, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (certificate, signedAt, check, level, _) = verified;
        var document = invited.Document;
        var signer = invited.Signer;
        var file = new StoredFile(SignedFileName.For(signedFile.FileName, request.Format), DocumentService.GetSignatureContentType(request.Format), blob.Size, blob.Sha256, blob.StorageKey);
        var media = signer.IsEuropean ? KeyMediaType.External : request.KeyMedia;
        var signature = document.AddSignature(signer.Id, request.Format, request.Packaging, level, media, file, certificate, signedAt, now, request.BaseSignatureId, check, signedFile.Sha256);
        invited.Package.AfterSignature(signer.Id, now);
        invited.Invitation.End(ExternalInvitationState.Signed, now);
        _ = await addressing.OpenAsync(invited.Package, now, cancellationToken);
        var details = $"{document.NumberInTrail}: {signer.Name}, {request.Format} {level}, {certificate.IssuerName}, № {certificate.SerialNumber}, {check}" + (conclusion is null ? string.Empty : $"; {conclusion}");
        packages.Record(AuditActions.ExternalSigned, invited.Package, document, details);
        await registration.SaveAsync(invited.Package, cancellationToken);
        return signature.Id;
    }

    /// <summary>
    /// Reads a stored file whole.
    /// </summary>
    /// <param name="file">The file.</param>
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
