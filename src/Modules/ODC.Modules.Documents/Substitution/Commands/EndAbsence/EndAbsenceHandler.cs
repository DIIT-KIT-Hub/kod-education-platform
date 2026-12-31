using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Modules.Documents.Substitution.Persistence;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Substitution.Commands.EndAbsence;

/// <summary>
/// Ends the absence and takes the requests back from the substitute, under the lock of the absence: a round of the upkeep
/// that announces it at the same moment goes before or after, never in between.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the absences.</param>
/// <param name="upkeep">Tells the substitute that nothing is asked of them any more.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class EndAbsenceHandler(OrganizationDbContext db, AbsenceDesk desk, RouteUpkeep upkeep, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<EndAbsenceCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(EndAbsenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await desk.MayManageAsync(request.MemberId, cancellationToken))
        {
            return AbsenceDesk.NotFound();
        }

        // Whoever could not name the substitute again takes none away (review R1-F03).
        if (await desk.CheckRecordingAsync(request.MemberId, cancellationToken) is { } refused)
        {
            return refused;
        }

        var today = desk.Today;
        return await ModelRules.InTransactionAsync<Result>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                await upkeep.LockAsync(request.Id, ct);
                var absence = await db.MemberAbsences.FirstOrDefaultAsync(a => a.Id == request.Id && a.MemberId == request.MemberId && a.EndedAt == null && a.EndsOn >= today, ct);
                if (absence is null)
                {
                    return Error.NotFound(Texts.T("Цю відсутність уже завершено або скасовано."));
                }

                absence.End(timeProvider.GetUtcNow());
                await upkeep.MarkAsync(absence, ct);
                audit.Add(
                    AuditActions.AbsenceEnded,
                    nameof(MemberAbsence),
                    absence.Id.ToString(),
                    string.Create(CultureInfo.InvariantCulture, $"{absence.StartsOn:yyyy-MM-dd} – {absence.EndsOn:yyyy-MM-dd}"));
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken);
    }
}
