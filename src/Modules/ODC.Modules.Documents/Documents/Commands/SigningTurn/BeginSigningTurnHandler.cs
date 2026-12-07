using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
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
/// <param name="timeProvider">The clock.</param>
internal sealed class BeginSigningTurnHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, TimeProvider timeProvider) : IRequestHandler<BeginSigningTurnCommand, Result<SigningSessionDto>>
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
            var document = await db.Documents
                .Include(static d => d.Signers)
                .Include(static d => d.Signatures)
                .FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);
            if (document is null)
            {
                return DocumentService.NotFound();
            }

            if (!document.IsAwaitingSignatureFrom(me))
            {
                // Someone who cannot see the document learns nothing of it, not even that it exists.
                if (!await desk.IsVisibleAsync(document.Id, cancellationToken))
                {
                    return DocumentService.NotFound();
                }

                return Error.Conflict(Texts.T("Документ зараз не очікує Вашого підпису."));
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

                var first = document.FirstSignature;
                var latest = first is not null && SignatureChain.IsCumulative(first.Format) ? document.LatestSignature : null;
                return new SigningSessionDto(latest?.Id, latest?.File.Sha256, first?.Format, first?.Packaging, latest is null ? 0 : document.Signatures.Count, expiresAt);
            }
            catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
            {
                // Someone signed or took the turn at the same moment: look again.
                db.DiscardChanges();
            }
        }
    }
}
