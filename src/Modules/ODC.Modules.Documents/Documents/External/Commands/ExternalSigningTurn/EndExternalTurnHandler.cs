using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.ExternalSigningTurn;

/// <summary>
/// Handles <see cref="EndExternalTurnCommand"/>.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Checks the invitation.</param>
internal sealed class EndExternalTurnHandler(OrganizationDbContext db, ExternalDesk desk) : IRequestHandler<EndExternalTurnCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(EndExternalTurnCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(proven: true, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        found.Value.Document.EndSigning(found.Value.Signer.Id);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The turn ends on its own when it expires; nothing else depends on giving it up early.
            db.DiscardChanges();
        }

        return Result.Success();
    }
}
