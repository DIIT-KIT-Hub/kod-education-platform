using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.RegisterAppeal;

/// <summary>
/// Registers an appeal: the index and the appeal are one transaction, so a refused one leaves no gap in the journal.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="registrar">Gives the indexes of the journals.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RegisterAppealHandler(OrganizationDbContext db, AppealDesk desk, JournalRegistrar registrar, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<RegisterAppealCommand, Result<Guid>>
{
    /// <summary>
    /// How many times a registration that lost its index to a parallel one is made.
    /// </summary>
    private const int Attempts = 3;

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(RegisterAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var appeal = request.Appeal;
        var unit = appeal.RegistrationUnitId!.Value;
        if (await desk.GetReaderAsync(cancellationToken) is not { } reader || !reader.ManagesUnit(unit) || !await desk.IsActiveUnitAsync(unit, cancellationToken))
        {
            return AppealDesk.WrongUnit();
        }

        var responsible = appeal.ResponsibleUnitId ?? unit;
        if (await desk.CheckAssignmentAsync(responsible, appeal.ExecutorId, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (appeal.TopicId is { } topic && !await db.AppealTopics.AnyAsync(t => t.Id == topic && t.IsActive, cancellationToken))
        {
            return Error.Validation(Texts.T("Оберіть тему зі списку."));
        }

        if (appeal.PreviousAppealId is { } previous && await desk.CheckPreviousAsync(previous, null, cancellationToken) is { } unknown)
        {
            return unknown;
        }

        return await DomainErrors.RunGuardedAsync(() => RegisterAsync(appeal, unit, responsible, reader.UserId, cancellationToken));
    }

    /// <summary>
    /// Takes the next index and saves the appeal; a lost race for the index is run again.
    /// </summary>
    /// <param name="request">What the registrar wrote down.</param>
    /// <param name="unitId">The unit that registers it.</param>
    /// <param name="responsibleId">The unit that answers it.</param>
    /// <param name="registrarId">Who registers it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The appeal.</returns>
    private async Task<Result<Guid>> RegisterAsync(AppealRegistrationRequestDto request, Guid unitId, Guid responsibleId, Guid registrarId, CancellationToken cancellationToken)
    {
        var facts = request.ToFacts();
        var calendar = await desk.GetCalendarAsync(cancellationToken);
        var journalId = BuiltInAppealJournals.Of(facts.Terms.Kind);
        var journal = await db.RegistrationJournals.IgnoreQueryFilters().AsNoTracking().FirstAsync(j => j.Id == journalId, cancellationToken);
        var unitCode = await db.OrganizationUnits.Where(u => u.Id == unitId).Select(static u => u.Code).FirstAsync(cancellationToken);
        for (var attempt = 1; ; attempt++)
        {
            var again = false;
            try
            {
                return await ModelRules.InTransactionAsync(
                    db,
                    async ct =>
                    {
                        // The connection failed and the strategy runs the body again: nothing of the time before counts.
                        if (again)
                        {
                            Forget();
                        }

                        again = true;
                        return await AddAsync(request, facts, journal, new Placement(unitId, unitCode, responsibleId, registrarId), calendar, ct);
                    },
                    (id, ct) => db.Appeals.AnyAsync(a => a.Id == id, ct),
                    cancellationToken);
            }
            catch (DbUpdateException exception) when (attempt < Attempts && DatabaseErrors.IsUniqueViolation(exception, AppealConfiguration.IndexIndex))
            {
                Forget();
            }
        }
    }

    /// <summary>
    /// Adds the appeal in the caller's transaction and saves it.
    /// </summary>
    /// <param name="request">What the registrar entered.</param>
    /// <param name="facts">What they wrote down.</param>
    /// <param name="journal">The journal of its kind.</param>
    /// <param name="placement">The units and the registrar.</param>
    /// <param name="calendar">The working days.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the appeal.</returns>
    private async Task<Guid> AddAsync(
        AppealRegistrationRequestDto request,
        AppealFacts facts,
        RegistrationJournal journal,
        Placement placement,
        WorkCalendar calendar,
        CancellationToken cancellationToken)
    {
        var stamp = await registrar.TakeAsync(journal, string.Empty, placement.UnitCode, cancellationToken);
        var moment = timeProvider.GetUtcNow();
        var appeal = new Appeal(facts, stamp, AppealDeadlines.Of(facts.Terms, calendar), placement.UnitId, placement.RegistrarId, moment);
        desk.Record(AuditActions.AppealRegistered, appeal);

        // An anonymous one is set aside: nobody is given it.
        if (appeal.IsOpen && (request.ExecutorId is not null || placement.ResponsibleId != placement.UnitId || request.IsControlled == true))
        {
            appeal.Assign(placement.ResponsibleId, request.ExecutorId, request.IsControlled == true, null, placement.RegistrarId, moment);
        }

        if (appeal.IsOpen && request.ReturnPlanned is { } reason)
        {
            appeal.PlanReturn(reason, placement.RegistrarId, moment);
        }

        db.Appeals.Add(appeal);
        await db.SaveChangesAsync(cancellationToken);
        return appeal.Id;
    }

    /// <summary>
    /// Forgets an attempt that did not succeed.
    /// </summary>
    private void Forget()
    {
        db.DiscardChanges();
        audit.Discard();
    }

    /// <summary>
    /// Where an appeal is registered and answered.
    /// </summary>
    /// <param name="UnitId">The unit that registers it.</param>
    /// <param name="UnitCode">The code of that unit.</param>
    /// <param name="ResponsibleId">The unit that answers it.</param>
    /// <param name="RegistrarId">Who registers it.</param>
    private sealed record Placement(Guid UnitId, string UnitCode, Guid ResponsibleId, Guid RegistrarId);
}
