using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.RemindAcquaintance;

/// <summary>
/// Takes the reminder of the day, if neither the cabinet nor anybody else has taken it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RemindAcquaintanceHandler(OrganizationDbContext db, AcquaintanceDesk desk, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<RemindAcquaintanceCommand, Result>
{
    /// <summary>
    /// The error code of a second reminder on one day.
    /// </summary>
    internal const string RemindedCode = "acquaintance_reminded";

    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemindAcquaintanceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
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

        var now = timeProvider.GetUtcNow();
        var today = DeadlineRules.DayOf(now);
        if (await db.AcquaintanceNotices.AnyAsync(n => n.RoundId == round.Id && n.Day == today, cancellationToken))
        {
            return Reminded();
        }

        if (!await db.AcquaintanceEntries.AnyAsync(e => e.RoundId == round.Id && e.State == AcquaintanceEntryState.Pending, cancellationToken))
        {
            return Error.Validation(Texts.T("Нагадувати нікому: усі вже ознайомилися."));
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            db.AcquaintanceNotices.Add(round.Remind(AcquaintanceNoticeKind.Requested, now, now));
            audit.Add(AuditActions.AcquaintanceReminded, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
            {
                // Another reminder of the day was a moment faster.
                db.DiscardChanges();
                audit.Discard();
                return Reminded();
            }
        });
    }

    /// <summary>
    /// The refusal of a second reminder on one day.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Reminded() => Error.Conflict(Texts.T("Сьогодні вже нагадували. Наступне нагадування можна надіслати завтра."), RemindedCode);
}
