using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.SigningTurn;

/// <summary>
/// Takes the turn and returns the version to add the signature to.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="taxNumbers">The taxpayer number the signer signs under (none: the window says so before the key is read).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class BeginSigningTurnHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, SignerTaxNumbers taxNumbers, TimeProvider timeProvider) : IRequestHandler<BeginSigningTurnCommand, Result<SigningSessionDto>>
{
    /// <summary>
    /// The error code of "another signer holds the signing turn" (the browser waits and asks again).
    /// </summary>
    private const string SigningTurnErrorCode = "signing_turn";

    /// <inheritdoc />
    public async Task<Result<SigningSessionDto>> HandleAsync(BeginSigningTurnCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!currentUser.Has(Permissions.Documents.Sign))
        {
            return DocumentService.CannotSign();
        }

        for (var attempt = 1; ; attempt++)
        {
            var document = await db.FirstOrDefaultSplitAsync(db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures), d => d.Id == request.Id, cancellationToken);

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

            // Without a taxpayer number the server would refuse the signature: the signer learns it before their key. An
            // unconfirmed one still takes the turn: the window confirms it (a signature of the cabinet's challenge) once
            // the key is read, before it signs; only the signature itself requires it confirmed (review R2-V01).
            if (attempt == 1 && await taxNumbers.RequireAsync(me, cancellationToken) is { IsSuccess: false } missing)
            {
                return missing.Error;
            }

            var now = timeProvider.GetUtcNow();
            if (document.IsSigningTurnHeldByOther(me, now))
            {
                var holder = await db.Members.AsNoTracking().FirstOrDefaultAsync(u => u.Id == document.SigningTurnUserId, cancellationToken);
                return new Error(
                    SigningTurnErrorCode,
                    Texts.T("Документ зараз підписує {0}. Додати свій підпис можна буде, щойно він завершить.", holder?.FullName ?? Texts.T("інший підписант")),
                    ErrorType.Conflict);
            }

            try
            {
                var expiresAt = document.BeginSigning(me, now);
                await db.SaveChangesAsync(cancellationToken);

                var latest = SignatureChain.IsCumulative(document.SignatureFormat) ? document.LatestSignature : null;
                return new SigningSessionDto(latest?.Id, latest?.File.Sha256, SignatureProfileDto.Of(document), latest is null ? 0 : document.Signatures.Count, expiresAt);
            }
            catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
            {
                // Someone signed or took the turn at the same moment: look again.
                db.DiscardChanges();
            }
        }
    }
}
