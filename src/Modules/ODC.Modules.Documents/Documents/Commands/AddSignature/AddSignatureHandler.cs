using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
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
/// Verifies the signature on the server, stores it and tells the next signers or the author.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="files">What becomes of an unsaved signature file.</param>
/// <param name="verifier">Verifies the signature file against the document.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="taxNumbers">The taxpayer number the signer signs under (confirmed by this account).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AddSignatureHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    IFileStorage fileStorage,
    DocumentFiles files,
    ISignatureVerifier verifier,
    DocumentService desk,
    IAuditLogger audit,
    SignerTaxNumbers taxNumbers,
    TimeProvider timeProvider) : IRequestHandler<AddSignatureCommand, Result<Guid>>
{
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

        if (command.Signature.Length is <= 0 or > FileRules.MaxSignatureSize)
        {
            return Error.Validation(Texts.T("Файл підпису порожній або завеликий. Підпишіть ще раз."));
        }

        var document = await db.FirstOrDefaultSplitAsync(db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures), d => d.Id == command.DocumentId, cancellationToken);

        // Someone who cannot see the document learns nothing of it, not even that it exists: a signer who left the
        // organization and came back as a guest no longer sees the route they were on as a member (review R7-N02).
        if (document is null || !await desk.IsVisibleAsync(document.Id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (!document.IsAwaitingSignatureFrom(me))
        {
            return Error.Conflict(Texts.T("Документ зараз не очікує Вашого підпису."));
        }

        // A signature in another format, packaging or level is refused before anything is read or verified.
        if (!document.IsSignedWith(command.Format, command.Packaging, command.Level))
        {
            return Error.Validation(Texts.T("Підпишіть документ у форматі, з розміщенням і рівнем підпису, які задав автор маршруту."));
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

        // The new file must be the previous version plus exactly one signature (the chain rules themselves are
        // enforced by Document.AddSignature, again after any reload).
        ReadOnlyMemory<byte>? previous = null;
        if (command.BaseSignatureId is { } baseId && SignatureChain.IsCumulative(command.Format))
        {
            if (document.Signatures.FirstOrDefault(s => s.Id == baseId) is not { } basis)
            {
                return Error.Conflict(Texts.T("Поки Ви підписували, документ підписав інший підписант. Підпишіть останню версію ще раз."));
            }

            previous = await ReadAsync(basis.File.StorageKey, cancellationToken);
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

        var verified = verifier.Verify(new SignatureEvidence(
            command.Format,
            await ReadAsync(document.File.StorageKey, cancellationToken),
            signed,
            previous,
            earliest - AllowedClockSkew,
            now + AllowedClockSkew,
            now,
            taxNumber.Value));
        if (!verified.IsSuccess)
        {
            return verified.Error;
        }

        var (certificate, signedAt, check) = verified.Value;
        await using var content = new MemoryStream(signed, writable: false);
        var blob = await fileStorage.SaveAsync(content, "signatures", FileRules.MaxSignatureSize, cancellationToken);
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
                        var file = new StoredFile(SignedFileName.For(document.File.FileName, command.Format), contentType, blob.Size, blob.Sha256, blob.StorageKey);
                        var signature = document.AddSignature(me, command.Format, command.Packaging, command.Level, command.KeyMedia, file, certificate, signedAt, now, command.BaseSignatureId, check);
                        audit.Add(AuditActions.DocumentSigned, nameof(Document), document.Id.ToString(), $"{document.RegistrationNumber}: {command.Format}, {certificate.IssuerName}, № {certificate.SerialNumber}, {check}");
                        await db.SaveChangesAsync(cancellationToken);
                        return signature.Id;
                    }
                    catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
                    {
                        // Another signer of a parallel route (or the author) saved the document first. An independent
                        // (XAdES) signature is still valid and is attached again; a cumulative one was made on a
                        // version that is no longer the newest, and AddSignature asks to sign the newest one instead.
                        db.DiscardChanges();
                        document = await db.FirstOrDefaultSplitAsync(db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures), d => d.Id == command.DocumentId, cancellationToken);
                        if (document is null)
                        {
                            return DocumentService.NotFound();
                        }
                    }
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
    /// Reads a stored file whole (a document or a signature file: both have a size limit).
    /// </summary>
    /// <param name="storageKey">The storage key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes.</returns>
    private async Task<byte[]> ReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        await using var stream = await fileStorage.OpenReadAsync(storageKey, cancellationToken);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, cancellationToken);
        return copy.ToArray();
    }
}
