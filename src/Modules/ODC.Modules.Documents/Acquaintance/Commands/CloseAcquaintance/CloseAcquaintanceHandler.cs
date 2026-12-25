using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.CloseAcquaintance;

/// <summary>
/// Closes the round.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CloseAcquaintanceHandler(OrganizationDbContext db, ICurrentUser currentUser, AcquaintanceDesk desk, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<CloseAcquaintanceCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(CloseAcquaintanceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await desk.FindRoundAsync(request.DocumentId, request.RoundId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (document, round) = found.Value;
        if (round.State != AcquaintanceRoundState.Open)
        {
            return AcquaintanceDesk.Closed();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            round.Close(me, timeProvider.GetUtcNow());
            audit.Add(AuditActions.AcquaintanceClosed, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
