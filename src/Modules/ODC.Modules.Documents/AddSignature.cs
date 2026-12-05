using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Domain;
using ODC.Modules.Documents.Persistence;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Kernel;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents;

/// <summary>
/// Attaches a qualified electronic signature created in the signer's browser (the private key never leaves it). In a
/// cumulative format the file must be the newest signed version plus exactly one signature.
/// </summary>
public static class AddSignature
{
    /// <summary>
    /// Allowed clock skew between the signer's browser and the server.
    /// </summary>
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Verifies the signature on the server, stores it and tells the next signers or the author.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="fileStorage">The private file storage.</param>
    /// <param name="verifier">Verifies the signature file against the document.</param>
    /// <param name="audit">The audit logger.</param>
    /// <param name="timeProvider">The clock.</param>
    internal sealed class Handler(
        OrganizationDbContext db,
        ICurrentUser currentUser,
        IFileStorage fileStorage,
        ISignatureVerifier verifier,
        IAuditLogger audit,
        TimeProvider timeProvider) : IRequestHandler<AddSignatureCommand, Result<Guid>>
    {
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
                return DocumentDesk.CannotSign();
            }

            if (command.Signature.Length is <= 0 or > FileRules.MaxSignatureSize)
            {
                return Error.Validation(Texts.T("Некоректний розмір файлу підпису."));
            }

            var document = await db.Documents
                .Include(static d => d.Signers)
                .Include(static d => d.Signatures)
                .FirstOrDefaultAsync(d => d.Id == command.DocumentId, cancellationToken);
            if (document is null || !document.IsAwaitingSignatureFrom(me))
            {
                return document is null ? DocumentDesk.NotFound() : Error.Conflict(Texts.T("Документ зараз не очікує Вашого підпису."));
            }

            var signer = await db.Members.AsNoTracking()
                .Where(m => m.Id == me)
                .Select(static m => new { m.LastName, m.FirstName, m.MiddleName })
                .FirstOrDefaultAsync(cancellationToken);
            if (signer is null)
            {
                return DocumentDesk.CannotSign();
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
            var verified = verifier.Verify(new SignatureEvidence(
                command.Format,
                await ReadAsync(document.File.StorageKey, cancellationToken),
                signed,
                previous,
                (document.SubmittedAt ?? now) - AllowedClockSkew,
                now + AllowedClockSkew,
                now,
                signer.LastName,
                signer.FirstName,
                signer.MiddleName));
            if (!verified.IsSuccess)
            {
                return verified.Error;
            }

            var (certificate, signedAt, check) = verified.Value;
            await using var content = new MemoryStream(signed, writable: false);
            var blob = await fileStorage.SaveAsync(content, "signatures", FileRules.MaxSignatureSize, cancellationToken);
            var contentType = DocumentDesk.SignatureContentType(command.Format);

            var result = await DomainErrors.GuardAsync<Guid>(async () =>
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
                    catch (DbUpdateConcurrencyException) when (attempt < DocumentDesk.MaxSaveAttempts)
                    {
                        // Another signer of a parallel route (or the author) saved the document first. An independent
                        // (XAdES) signature is still valid and is attached again; a cumulative one was made on a
                        // version that is no longer the newest, and AddSignature asks to sign the newest one instead.
                        db.DiscardChanges();
                        document = await db.Documents
                            .Include(static d => d.Signers)
                            .Include(static d => d.Signatures)
                            .FirstOrDefaultAsync(d => d.Id == command.DocumentId, cancellationToken);
                        if (document is null)
                        {
                            return DocumentDesk.NotFound();
                        }
                    }
                }
            });

            if (!result.IsSuccess)
            {
                await fileStorage.DeleteAsync(blob.StorageKey, CancellationToken.None);
            }

            return result;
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

    /// <summary>
    /// <c>POST /api/v1/documents/{id}/signatures</c> (multipart).
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api)
            => DocumentDesk.MapDocuments(api)
                .MapPost("{id:guid}/signatures", HandleAsync)
                .RequirePermission(Permissions.Documents.Sign)
                .WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxSignatureSize + (1024 * 1024)));

        /// <summary>
        /// Attaches a qualified electronic signature created in the signer's browser.
        /// </summary>
        /// <param name="id">The document.</param>
        /// <param name="form">The signature parameters.</param>
        /// <param name="signature">The signature file.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>201 with the new identifier.</returns>
        private static async Task<Results<Created<CreatedId>, ProblemHttpResult>> HandleAsync(
            Guid id,
            [FromForm] SignatureUploadForm form,
            IFormFile signature,
            IRequestHandler<AddSignatureCommand, Result<Guid>> handler,
            CancellationToken cancellationToken)
        {
            await using var content = signature.OpenReadStream();
            var result = await handler.HandleAsync(
                new AddSignatureCommand(
                    id,
                    form.Format,
                    form.Packaging,
                    form.Level,
                    form.KeyMedia,
                    new FileUpload(content, signature.FileName, signature.ContentType, signature.Length),
                    form.BaseSignatureId),
                cancellationToken);
            return result.ToCreated(signatureId => $"{ApiEndpoints.Base}/documents/{id}/signatures/{signatureId}/file");
        }
    }
}
