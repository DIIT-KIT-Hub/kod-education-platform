using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Seals.Dtos;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.SigningTurn;

/// <summary>
/// Takes the turn and returns the version to add the signature to.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="steps">Whose step the person takes, and whether it asks for their signature or for the seal.</param>
/// <param name="seals">The organization whose seal the document needs (none without a code: the window says so before the key is read).</param>
/// <param name="taxNumbers">The taxpayer number the signer signs under (none: the window says so before the key is read).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class BeginSigningTurnHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, SigningSteps steps, SealKeepers seals, SignerTaxNumbers taxNumbers, TimeProvider timeProvider) : IRequestHandler<BeginSigningTurnCommand, Result<SigningSessionDto>>
{
    /// <inheritdoc />
    public async Task<Result<SigningSessionDto>> HandleAsync(BeginSigningTurnCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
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

            var found = await steps.RequireAsync(document, me, cancellationToken);
            if (!found.IsSuccess)
            {
                if (document.AnnulledAt is not null)
                {
                    return Error.Conflict(Texts.T("Документ анульовано за згодою сторін, тому підписати його не можна."));
                }

                return found.Error;
            }

            var step = found.Value;
            SealingOrganizationDto? seal = null;
            if (step.IsSeal)
            {
                var organization = await seals.FindOrganizationAsync(document.OrganizationUnitId, cancellationToken);
                if (!organization.IsSuccess)
                {
                    return organization.Error;
                }

                seal = new SealingOrganizationDto(organization.Value.Name, organization.Value.Code);
            }

            // Without a taxpayer number the server would refuse the signature: the signer learns it before their key. An
            // unconfirmed one still takes the turn: the window confirms it (a signature of the cabinet's challenge) once
            // the key is read, before it signs; only the signature itself requires it confirmed (review R2-V01). The seal is
            // the organization's: the number of whoever puts it decides nothing.
            if (attempt == 1 && !step.IsSeal && await taxNumbers.RequireAsync(me, cancellationToken) is { IsSuccess: false } missing)
            {
                return missing.Error;
            }

            var now = timeProvider.GetUtcNow();
            if (await desk.CheckTurnAsync(document, me, now, cancellationToken) is { } taken)
            {
                return taken;
            }

            try
            {
                var expiresAt = document.BeginSigning(me, now, step.Acting.ActedFor);
                await db.SaveChangesAsync(cancellationToken);

                var latest = SignatureChain.IsCumulative(document.SignatureFormat) ? document.LatestSignature : null;
                return new SigningSessionDto(latest?.Id, latest?.File.Sha256, SignatureProfileDto.Of(document), latest is null ? 0 : document.Signatures.Count, expiresAt, seal);
            }
            catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
            {
                // Someone signed or took the turn at the same moment: look again.
                db.DiscardChanges();
            }
        }
    }
}
