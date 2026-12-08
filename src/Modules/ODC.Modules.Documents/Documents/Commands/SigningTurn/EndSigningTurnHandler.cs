using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.SigningTurn;

/// <summary>
/// Gives up the turn when the current user holds it.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
internal sealed class EndSigningTurnHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk) : IRequestHandler<EndSigningTurnCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(EndSigningTurnCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var document = await db.Documents.Include(static d => d.Signers).FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);

        // Only a signer of the document who still sees it holds a turn on it; for anyone else it is not there (as when
        // opening it), a former member let in again as a guest included (review R7-N02).
        if (document is null || !document.Signers.Any(s => s.UserId == me) || !await desk.IsVisibleAsync(document.Id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (document.SigningTurnUserId != me)
        {
            return Result.Success();
        }

        document.EndSigning(me);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The turn ends on its own when it expires; nothing else depends on giving it up early.
        }

        return Result.Success();
    }
}
