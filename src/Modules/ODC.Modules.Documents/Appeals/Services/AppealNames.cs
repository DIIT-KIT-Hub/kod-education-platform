using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Names what appeals refer to and describes the rows of a list, with one statement for the people, the units and the topics
/// of a page each (scoped).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealNames(OrganizationDbContext db, TimeProvider timeProvider)
{
    /// <summary>
    /// Describes appeals in the order they are given.
    /// </summary>
    /// <param name="reader">What the user reads.</param>
    /// <param name="appeals">The appeals.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows.</returns>
    public async Task<List<AppealListItemDto>> DescribeAsync(AppealReader reader, IReadOnlyList<Appeal> appeals, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(appeals);
        if (appeals.Count == 0)
        {
            return [];
        }

        var people = await GetPeopleAsync(appeals.Select(static a => a.ExecutorId).OfType<Guid>(), cancellationToken);
        var units = await GetUnitsAsync(appeals.Select(static a => a.ResponsibleUnitId), cancellationToken);
        var topics = await GetTopicsAsync(appeals.Select(static a => a.TopicId).OfType<Guid>(), cancellationToken);
        var now = timeProvider.GetUtcNow();
        List<AppealListItemDto> rows = [];
        foreach (var appeal in appeals)
        {
            var isShown = reader.SeesApplicant(appeal);
            rows.Add(new AppealListItemDto(
                appeal.Id,
                appeal.Index,
                appeal.RegisteredOn,
                appeal.Kind,
                appeal.Subject,
                isShown ? appeal.ApplicantName : null,
                appeal.IsAnonymous,
                appeal.ErasedAt is not null,
                !isShown,
                appeal.TopicId is { } topic ? topics.GetValueOrDefault(topic) : null,
                units.GetValueOrDefault(appeal.ResponsibleUnitId) ?? new UnitRefDto(appeal.ResponsibleUnitId, string.Empty),
                appeal.ExecutorId is { } executor ? NameOf(people, executor) : null,
                appeal.DueOn,
                appeal.DueAt,
                appeal.IsOpen,
                appeal.IsOverdue(now),
                appeal.State,
                appeal.Outcome,
                appeal.IsControlled));
        }

        return rows;
    }

    /// <summary>
    /// Reads the names of people.
    /// </summary>
    /// <param name="ids">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names by person.</returns>
    public async Task<Dictionary<Guid, UserRefDto>> GetPeopleAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var people = ids.Distinct().ToList();
        return people.Count == 0
            ? []
            : await db.Members.AsNoTracking()
                .Where(m => people.Contains(m.Id))
                .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty), m.PhotoId))
                .ToDictionaryAsync(static m => m.Id, cancellationToken);
    }

    /// <summary>
    /// Reads the names of units.
    /// </summary>
    /// <param name="ids">The units.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names by unit.</returns>
    public async Task<Dictionary<Guid, UnitRefDto>> GetUnitsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var units = ids.Distinct().ToList();
        return await db.OrganizationUnits.AsNoTracking()
            .Where(u => units.Contains(u.Id))
            .Select(static u => new UnitRefDto(u.Id, u.Name))
            .ToDictionaryAsync(static u => u.Id, cancellationToken);
    }

    /// <summary>
    /// Reads the names of topics.
    /// </summary>
    /// <param name="ids">The topics.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names by topic.</returns>
    public async Task<Dictionary<Guid, AppealTopicOptionDto>> GetTopicsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var topics = ids.Distinct().ToList();
        return topics.Count == 0
            ? []
            : await db.AppealTopics.AsNoTracking()
                .Where(t => topics.Contains(t.Id))
                .Select(static t => new AppealTopicOptionDto(t.Id, t.Name))
                .ToDictionaryAsync(static t => t.Id, cancellationToken);
    }

    /// <summary>
    /// Names a person.
    /// </summary>
    /// <param name="people">The people who were read.</param>
    /// <param name="id">The person.</param>
    /// <returns>Their name, empty when the profile is gone.</returns>
    internal static UserRefDto NameOf(Dictionary<Guid, UserRefDto> people, Guid id) => people.GetValueOrDefault(id) ?? new UserRefDto(id, string.Empty, null);
}
