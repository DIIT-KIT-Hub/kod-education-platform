using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// Describes the rows of a list of resolutions, for the lists and their export alike (scoped): the names and the documents
/// of a page are read with one statement each.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which titles are withheld from the reader.</param>
/// <param name="calendars">Reads the working days.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ResolutionRows(OrganizationDbContext db, DocumentVisibility visibility, WorkCalendars calendars, TimeProvider timeProvider)
{
    /// <summary>
    /// Describes resolutions in the order they are given.
    /// </summary>
    /// <param name="resolutions">The resolutions the reader sees (without their people).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows.</returns>
    public async Task<List<ResolutionListItemDto>> DescribeAsync(IReadOnlyList<Resolution> resolutions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolutions);
        if (resolutions.Count == 0)
        {
            return [];
        }

        var ids = resolutions.Select(static r => r.Id).ToList();
        var parts = await db.ResolutionAssignees.AsNoTracking()
            .Where(a => ids.Contains(a.ResolutionId) && (a.Part == ResolutionPart.Responsible || a.State == ResolutionPartState.Reported))
            .Select(static a => new { a.ResolutionId, a.UserId, a.Part, a.State })
            .ToListAsync(cancellationToken);
        var responsible = parts.Where(static p => p.Part == ResolutionPart.Responsible).ToDictionary(static p => p.ResolutionId, static p => p.UserId);
        var reported = parts.Where(static p => p.State == ResolutionPartState.Reported).Select(static p => p.ResolutionId).ToHashSet();

        var documentIds = resolutions.Select(static r => r.DocumentId).Distinct().ToList();
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var documents = await db.Documents.AsNoTracking()
            .Where(d => documentIds.Contains(d.Id))
            .Select(d => new { d.Id, d.RegistrationNumber, Title = withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title })
            .ToDictionaryAsync(static d => d.Id, cancellationToken);

        var people = resolutions.Select(static r => r.AuthorId).Concat(responsible.Values).Distinct().ToList();
        var names = await db.Members.AsNoTracking()
            .Where(m => people.Contains(m.Id))
            .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty), m.PhotoId))
            .ToDictionaryAsync(static m => m.Id, cancellationToken);

        var today = DeadlineRules.DayOf(timeProvider.GetUtcNow());
        var calendar = await calendars.GetAsync(cancellationToken);
        List<ResolutionListItemDto> rows = [];
        foreach (var resolution in resolutions)
        {
            var document = documents.GetValueOrDefault(resolution.DocumentId);
            rows.Add(new ResolutionListItemDto(
                resolution.Id,
                resolution.DocumentId,
                document?.RegistrationNumber,
                document?.Title ?? string.Empty,
                resolution.Text,
                NameOf(names, resolution.AuthorId),
                NameOf(names, responsible.GetValueOrDefault(resolution.Id)),
                resolution.State,
                resolution.State == ResolutionState.Active && reported.Contains(resolution.Id),
                resolution.IsControlled,
                resolution.DueOn,
                resolution.DueOn is { } day ? DeadlineRules.EndOf(day) : null,
                resolution.State == ResolutionState.Active && resolution.ExecutedOn is null && resolution.DueOn < today,
                resolution.ExecutedOn > resolution.DueOn,
                resolution.ExecutedOn,
                resolution.CreatedAt,
                ResolutionDays.Of(resolution, today, calendar),
                resolution.SignedWording is not null,
                resolution.IsChangedAfterSigning));
        }

        return rows;
    }

    /// <summary>
    /// Names a person.
    /// </summary>
    /// <param name="names">The people who were read.</param>
    /// <param name="id">The person.</param>
    /// <returns>Their name, empty when the profile is gone.</returns>
    private static UserRefDto NameOf(Dictionary<Guid, UserRefDto> names, Guid id) => names.GetValueOrDefault(id) ?? new UserRefDto(id, string.Empty, null);
}
