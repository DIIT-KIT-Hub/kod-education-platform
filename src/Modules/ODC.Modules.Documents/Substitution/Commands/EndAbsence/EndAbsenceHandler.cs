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
/// Ends the absence and takes the requests back from the substitute.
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

        var today = desk.Today;
        var absence = await db.MemberAbsences.FirstOrDefaultAsync(a => a.Id == request.Id && a.MemberId == request.MemberId && a.EndedAt == null && a.EndsOn >= today, cancellationToken);
        if (absence is null)
        {
            return Error.NotFound(Texts.T("Цю відсутність уже завершено або скасовано."));
        }

        absence.End(timeProvider.GetUtcNow());
        await upkeep.MarkAsync(absence, cancellationToken);
        audit.Add(
            AuditActions.AbsenceEnded,
            nameof(MemberAbsence),
            absence.Id.ToString(),
            string.Create(CultureInfo.InvariantCulture, $"{absence.StartsOn:yyyy-MM-dd} – {absence.EndsOn:yyyy-MM-dd}"));
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
