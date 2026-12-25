using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.ExternalSigningTurn;

/// <summary>
/// Handles <see cref="BeginExternalTurnCommand"/>, like the turn of a member.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Checks the invitation.</param>
/// <param name="time">The clock.</param>
internal sealed class BeginExternalTurnHandler(OrganizationDbContext db, ExternalDesk desk, TimeProvider time) : IRequestHandler<BeginExternalTurnCommand, Result<SigningSessionDto>>
{
    /// <inheritdoc />
    public async Task<Result<SigningSessionDto>> HandleAsync(BeginExternalTurnCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        for (var attempt = 1; ; attempt++)
        {
            var found = await desk.FindAsync(proven: true, cancellationToken);
            if (!found.IsSuccess)
            {
                return found.Error;
            }

            var document = found.Value.Document;
            var signer = found.Value.Signer.Id;
            var now = time.GetUtcNow();
            if (ExternalSigningRules.Refuse(document, signer, now) is { } refused)
            {
                return refused;
            }

            try
            {
                var expiresAt = document.BeginSigning(signer, now);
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
