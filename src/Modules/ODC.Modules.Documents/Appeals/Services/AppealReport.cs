using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Counts the appeals registered within a period (scoped), those of the units whose appeals the user manages or views. It
/// names no applicant. The form of the state statistics is not reproduced.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="names">Names units and topics.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealReport(OrganizationDbContext db, AppealDesk desk, AppealNames names, TimeProvider timeProvider)
{
    /// <summary>
    /// The longest period of a report, in days.
    /// </summary>
    public const int MaxDays = 1830;

    /// <summary>
    /// Counts the appeals.
    /// </summary>
    /// <param name="from">The first Kyiv day of the registration.</param>
    /// <param name="to">The last one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The report, or the refusal.</returns>
    public async Task<Result<AppealReportDto>> BuildAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (await desk.GetReaderAsync(cancellationToken) is not { ReadsUnits: true } reader)
        {
            return Error.Forbidden();
        }

        if (from > to || to.DayNumber - from.DayNumber > MaxDays)
        {
            return Error.Validation(Texts.T("Оберіть період не довший за п'ять років: перший день не може бути пізнішим за останній."));
        }

        var now = timeProvider.GetUtcNow();
        var appeals = db.Appeals.AsNoTracking().Where(a => a.RegisteredOn >= from && a.RegisteredOn <= to);
        if (reader is { Managed: { } managed, Viewed: { } viewed })
        {
            // Only the appeals of the units: what a person carries out elsewhere is no part of their report.
            List<Guid> units = [.. managed.Union(viewed)];
            appeals = appeals.Where(a => units.Contains(a.RegistrationUnitId) || units.Contains(a.ResponsibleUnitId));
        }

        var counted = await appeals
            .GroupBy(a => new
            {
                a.Kind,
                a.Way,
                a.Outcome,
                a.TopicId,
                a.ResponsibleUnitId,
                a.IsCollective,
                a.IsRepeated,
                IsConsidered = a.State != AppealState.NotConsidered,
                IsFulfilled = a.FulfilledAt != null,
                IsInTime = a.FulfilledAt != null && a.FulfilledAt <= (a.FinishBy ?? a.DueAt),
                IsPastDue = a.DueAt < now,
            })
            .Select(static g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var groups = counted.ConvertAll(static g => new AppealReportGroup(
            g.Key.Kind,
            g.Key.Way,
            g.Key.Outcome,
            g.Key.TopicId,
            g.Key.ResponsibleUnitId,
            g.Key.IsCollective,
            g.Key.IsRepeated,
            g.Key.IsConsidered,
            g.Key.IsFulfilled,
            g.Key.IsInTime,
            g.Key.IsPastDue,
            g.Count));

        var unitNames = await names.GetUnitsAsync(groups.Select(static g => g.UnitId), cancellationToken);
        var topicNames = await names.GetTopicsAsync(groups.Select(static g => g.TopicId).OfType<Guid>(), cancellationToken);
        return new AppealReportDto(
            from,
            to,
            CountOf(AppealTexts.Of(AppealReportDimension.Total), groups),
            groups.Where(static g => g.IsCollective).Sum(static g => g.Count),
            groups.Where(static g => g.IsRepeated).Sum(static g => g.Count),
            [
                Section(AppealReportDimension.Kind, groups, static g => (int)g.Kind, static g => AppealTexts.Of(g.Kind)),
                Section(AppealReportDimension.Topic, groups, static g => g.TopicId ?? Guid.Empty, g => g.TopicId is { } topic ? topicNames.GetValueOrDefault(topic)?.Name ?? string.Empty : Texts.In("appeal", "Без теми")),
                Section(AppealReportDimension.Way, groups, static g => (int)g.Way, static g => AppealTexts.Of(g.Way)),
                Section(AppealReportDimension.Outcome, groups.FindAll(static g => g.IsConsidered), static g => g.Outcome is { } outcome ? (int)outcome : int.MaxValue, static g => AppealTexts.Of(g.Outcome)),
                Section(AppealReportDimension.Unit, groups, static g => g.UnitId, g => unitNames.GetValueOrDefault(g.UnitId)?.Name ?? string.Empty),
            ]);
    }

    /// <summary>
    /// Counts the appeals by one thing.
    /// </summary>
    /// <typeparam name="TKey">What they are told apart by.</typeparam>
    /// <param name="dimension">The section.</param>
    /// <param name="groups">The counted groups.</param>
    /// <param name="key">What tells them apart.</param>
    /// <param name="name">Names a row.</param>
    /// <returns>The section, the most numerous row first.</returns>
    private static AppealReportSectionDto Section<TKey>(AppealReportDimension dimension, List<AppealReportGroup> groups, Func<AppealReportGroup, TKey> key, Func<AppealReportGroup, string> name)
        where TKey : notnull
        => new(
            dimension,
            AppealTexts.Of(dimension),
            [
                .. groups
                    .GroupBy(key)
                    .Select(g => CountOf(name(g.First()), g))
                    .OrderByDescending(static r => r.Received)
                    .ThenBy(static r => r.Name, StringComparer.CurrentCulture),
            ]);

    /// <summary>
    /// Counts a row: every appeal is answered in time, late, still waiting, or not considered.
    /// </summary>
    /// <param name="name">The name of the row.</param>
    /// <param name="groups">Its groups.</param>
    /// <returns>The row.</returns>
    private static AppealReportRowDto CountOf(string name, IEnumerable<AppealReportGroup> groups)
    {
        var (received, inTime, late, pending, overdue, aside) = (0, 0, 0, 0, 0, 0);
        foreach (var group in groups)
        {
            received += group.Count;
            if (!group.IsConsidered)
            {
                aside += group.Count;
            }
            else if (group.IsFulfilled)
            {
                inTime += group.IsInTime ? group.Count : 0;
                late += group.IsInTime ? 0 : group.Count;
            }
            else
            {
                pending += group.Count;
                overdue += group.IsPastDue ? group.Count : 0;
            }
        }

        return new AppealReportRowDto(name, received, inTime, late, pending, overdue, aside);
    }
}
