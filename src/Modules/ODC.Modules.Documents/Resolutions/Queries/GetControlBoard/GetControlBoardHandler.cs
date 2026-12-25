using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;

/// <summary>
/// Counts what the control list shows the user, by the responsible person in one statement; the units are those of their
/// positions now. An execution is counted by the day of the report, not of its acceptance.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="register">Finds the resolutions under control.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetControlBoardHandler(OrganizationDbContext db, ResolutionRegister register, PositionDirectory directory, TimeProvider timeProvider)
    : IRequestHandler<GetControlBoardQuery, Result<ControlBoardDto>>
{
    /// <summary>
    /// The period when none is asked for.
    /// </summary>
    public const int DefaultDays = 30;

    /// <summary>
    /// The most people of an answer.
    /// </summary>
    private const int MaxPeople = 100;

    /// <summary>
    /// The periods, in days.
    /// </summary>
    private static readonly int[] Periods = [DefaultDays, 90, 365];

    /// <summary>
    /// Whether a period is one the board has.
    /// </summary>
    /// <param name="days">The period, in days.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsPeriod(int days) => Periods.Contains(days);

    /// <inheritdoc />
    public async Task<Result<ControlBoardDto>> HandleAsync(GetControlBoardQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsPeriod(request.Days))
        {
            return Error.Validation(Texts.T("Оберіть період: 30, 90 або 365 днів."));
        }

        var today = DeadlineRules.DayOf(timeProvider.GetUtcNow());
        var soon = today.AddDays(ResolutionRegister.SoonDays);
        var from = today.AddDays(1 - request.Days);
        var resolutions = await register.FindAsync(ResolutionListScope.Controlled, null, null, cancellationToken);
        var figures = await resolutions
            .Select(static r => new { r.State, r.DueOn, r.ExecutedOn, UserId = r.Assignees.Where(a => a.Part == ResolutionPart.Responsible).Select(a => a.UserId).First() })
            .GroupBy(static r => r.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                Active = g.Count(r => r.State == ResolutionState.Active && r.ExecutedOn == null),
                Overdue = g.Count(r => r.State == ResolutionState.Active && r.ExecutedOn == null && r.DueOn < today),
                DueSoon = g.Count(r => r.State == ResolutionState.Active && r.ExecutedOn == null && r.DueOn >= today && r.DueOn <= soon),
                Reported = g.Count(r => r.State == ResolutionState.Active && r.ExecutedOn != null),
                InTime = g.Count(r => r.State == ResolutionState.Done && r.ExecutedOn >= from && (r.DueOn == null || r.ExecutedOn <= r.DueOn)),
                Late = g.Count(r => r.State == ResolutionState.Done && r.ExecutedOn >= from && r.ExecutedOn > r.DueOn),
                NotExecuted = g.Count(r => r.State == ResolutionState.Active && r.ExecutedOn == null && r.DueOn >= from && r.DueOn < today),
            })
            .ToListAsync(cancellationToken);

        var shown = figures.FindAll(static f => f.Active + f.InTime + f.Late > 0);
        var people = shown.ConvertAll(static f => f.UserId);
        var positions = await directory.GetPrimaryAsync(people, cancellationToken);
        var names = await db.Members.AsNoTracking()
            .Where(m => people.Contains(m.Id))
            .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty), m.PhotoId))
            .ToDictionaryAsync(static m => m.Id, cancellationToken);

        var units = shown
            .GroupBy(f => positions.GetValueOrDefault(f.UserId)?.UnitId)
            .Select(g => new ControlBoardUnitDto(
                g.Key,
                positions.GetValueOrDefault(g.First().UserId)?.UnitName ?? Texts.T("Без посади"),
                g.Sum(static f => f.Active),
                g.Sum(static f => f.Overdue),
                g.Sum(static f => f.InTime),
                g.Sum(static f => f.Late),
                g.Sum(static f => f.NotExecuted)))
            .OrderByDescending(static u => u.Overdue)
            .ThenBy(static u => u.Name, StringComparer.CurrentCulture)
            .ToList();
        var rows = shown
            .Select(f => new ControlBoardPersonDto(
                names.GetValueOrDefault(f.UserId) ?? new UserRefDto(f.UserId, string.Empty, null),
                positions.GetValueOrDefault(f.UserId)?.InUnit,
                f.Active,
                f.Overdue,
                f.InTime,
                f.Late,
                f.NotExecuted))
            .OrderByDescending(static p => p.Overdue)
            .ThenByDescending(static p => p.Late)
            .ThenBy(static p => p.Person.FullName, StringComparer.CurrentCulture)
            .Take(MaxPeople)
            .ToList();
        var takenOff = await (await register.FindRemovalsAsync(from, cancellationToken)).CountAsync(cancellationToken);
        return new ControlBoardDto(
            request.Days,
            figures.Sum(static f => f.Active),
            figures.Sum(static f => f.Overdue),
            figures.Sum(static f => f.DueSoon),
            figures.Sum(static f => f.Reported),
            figures.Sum(static f => f.InTime),
            figures.Sum(static f => f.Late),
            units,
            rows,
            figures.Sum(static f => f.NotExecuted),
            takenOff);
    }
}
