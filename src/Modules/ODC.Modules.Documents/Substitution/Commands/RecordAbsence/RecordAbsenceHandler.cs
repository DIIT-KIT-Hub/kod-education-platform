using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Modules.Documents.Substitution.Persistence;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Substitution.Commands.RecordAbsence;

/// <summary>
/// Records an absence under the lock of its people; one that begins today gives the documents to the substitute at once.
/// Whoever did not record it themselves — the person or their substitute — is told of it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The rules of the absences.</param>
/// <param name="upkeep">Tells the substitute of the documents.</param>
/// <param name="stepUp">Tells whether an administrator confirmed lately that it is them.</param>
/// <param name="domainEvents">Tells the person and the substitute.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RecordAbsenceHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    AbsenceDesk desk,
    RouteUpkeep upkeep,
    IStepUp stepUp,
    DomainEvents domainEvents,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<RecordAbsenceCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(RecordAbsenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!await desk.MayManageAsync(request.MemberId, cancellationToken))
        {
            return AbsenceDesk.NotFound();
        }

        if (!await desk.MayRecordAsync(request.MemberId, cancellationToken))
        {
            return Error.Forbidden(Texts.T("Ця людина має більше прав, ніж Ви. Відсутність і заступника записує вона сама у своєму профілі або адміністратор із такими самими правами."));
        }

        // Somebody else's documents go to the substitute: a sign-in left open must not be enough for that.
        if (request.MemberId != me && await stepUp.RefusalAsync(cancellationToken) is { } unconfirmed)
        {
            return unconfirmed;
        }

        var today = desk.Today;
        if (request.StartsOn < today)
        {
            return Error.Validation(Texts.T("Перший день відсутності не може бути в минулому."));
        }

        if (request.StartsOn.DayNumber - today.DayNumber > MemberAbsence.MaxDays)
        {
            return Error.Validation(Texts.T("Відсутність можна запланувати щонайбільше на {0} днів наперед.", MemberAbsence.MaxDays));
        }

        // An administrator gives nobody's tasks to themselves: the person, or another administrator, does.
        if (request.MemberId != me && request.SubstituteId == me)
        {
            return Error.Validation(Texts.T("Призначити заступником себе може лише сама відсутня людина або інший адміністратор."));
        }

        var possible = await desk.GetPossibleSubstitutesAsync(request.MemberId, cancellationToken);
        if (!await possible.AnyAsync(m => m.Id == request.SubstituteId, cancellationToken))
        {
            return Error.Validation(Texts.T("Ця людина не може заступати: їй бракує прав на документи, які має відсутній працівник."));
        }

        return await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                await desk.LockAsync([request.MemberId, request.SubstituteId], ct);
                var absence = new MemberAbsence(request.MemberId, request.SubstituteId, request.StartsOn, request.EndsOn, request.Note, me, timeProvider.GetUtcNow());
                if (await desk.CheckAsync(absence, ct) is { } refusal)
                {
                    return Result<Guid>.Failure(refusal);
                }

                db.MemberAbsences.Add(absence);
                await upkeep.MarkAsync(absence, ct);
                audit.Add(
                    AuditActions.AbsenceRecorded,
                    nameof(MemberAbsence),
                    absence.Id.ToString(),
                    string.Create(CultureInfo.InvariantCulture, $"{absence.StartsOn:yyyy-MM-dd} – {absence.EndsOn:yyyy-MM-dd}"));
                domainEvents.Raise(new AbsenceRecorded(absence.Id, me, absence.MemberId, absence.SubstituteId, absence.StartsOn, absence.EndsOn));
                await db.SaveChangesAsync(ct);
                return absence.Id;
            },
            async (created, ct) => created.IsSuccess && await db.MemberAbsences.AnyAsync(a => a.Id == created.Value, ct),
            cancellationToken));
    }
}
