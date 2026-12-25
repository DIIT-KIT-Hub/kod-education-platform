using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// Describes resolutions for the card of a document (scoped): the people by their profiles as they are now, and of the
/// documents the reports name only those the reader sees.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="visibility">Which documents the reader sees.</param>
/// <param name="calendars">Reads the working days.</param>
internal sealed class ResolutionReader(OrganizationDbContext db, PositionDirectory directory, DocumentVisibility visibility, WorkCalendars calendars)
{
    /// <summary>
    /// Describes the resolutions a person reads.
    /// </summary>
    /// <param name="view">The resolutions of the document as they see them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The resolutions, each one followed by those under it.</returns>
    public async Task<List<ResolutionDto>> DescribeAsync(ResolutionView view, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(view);
        var shown = view.Tree.InOrder().FindAll(r => view.Readable.Contains(r.Id));
        if (shown.Count == 0)
        {
            return [];
        }

        var ids = shown.ConvertAll(static r => r.Id);
        var changes = await db.ResolutionDueChanges.AsNoTracking()
            .Where(c => ids.Contains(c.ResolutionId))
            .OrderByDescending(static c => c.ChangedAt)
            .ToListAsync(cancellationToken);
        var controls = await db.ResolutionControlChanges.AsNoTracking()
            .Where(c => ids.Contains(c.ResolutionId))
            .OrderByDescending(static c => c.ChangedAt)
            .ToListAsync(cancellationToken);
        var signatures = await db.ResolutionSignatures.AsNoTracking()
            .Where(s => ids.Contains(s.ResolutionId))
            .OrderByDescending(static s => s.SignedAt)
            .Select(static s => new { s.Id, s.ResolutionId, s.Wording, s.SignedAt })
            .ToListAsync(cancellationToken);
        var people = shown
            .SelectMany(static r => r.Assignees.SelectMany(static a => new[] { a.UserId, a.ReportedById, a.DecidedById }).Append(r.AuthorId))
            .Concat(changes.Select(static c => (Guid?)c.UserId))
            .Concat(controls.Select(static c => (Guid?)c.UserId))
            .OfType<Guid>()
            .Distinct()
            .ToList();
        var names = await db.Members.AsNoTracking()
            .Where(m => people.Contains(m.Id))
            .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty), m.PhotoId))
            .ToDictionaryAsync(static m => m.Id, cancellationToken);
        var positions = await directory.GetPrimaryAsync(people, cancellationToken);
        var answers = await GetAnswersAsync(shown, cancellationToken);
        var moved = changes.ToLookup(static c => c.ResolutionId);
        var watched = controls.ToLookup(static c => c.ResolutionId);
        var signed = signatures.ToLookup(static s => s.ResolutionId);
        var calendar = await calendars.GetAsync(cancellationToken);
        var levels = LevelsOf(shown);
        var today = DeadlineRules.DayOf(view.Moment);

        ResolutionAssigneeDto PartOf(Resolution resolution, ResolutionAssignee part)
        {
            var substitute = part.ReportedById == part.UserId ? null : part.ReportedById;
            return new ResolutionAssigneeDto(
                NameOf(names, part.UserId),
                positions.GetValueOrDefault(part.UserId)?.InUnit,
                part.Part,
                part.State,
                part.ReportText,
                part.ReportedAt,
                substitute is { } reporter ? NameOf(names, reporter) : null,
                part.DecidedById is { } judge ? NameOf(names, judge) : null,
                part.DecidedAt,
                part.ReturnReason,
                [.. part.Answers.Select(a => answers.GetValueOrDefault(a.DocumentId)).OfType<ResolutionAnswerDto>()],
                view.MayReport(resolution, part));
        }

        return shown.ConvertAll(r => new ResolutionDto(
            r.Id,
            r.ParentId is { } parent && levels.ContainsKey(parent) ? parent : null,
            levels[r.Id],
            NameOf(names, r.AuthorId),
            r.Text,
            r.DueOn,
            r.DueOn is { } day ? DeadlineRules.EndOf(day) : null,
            r.IsControlled,
            r.State,
            r.State == ResolutionState.Active && r.ExecutedOn is null && r.DueOn < today,
            r.ExecutedOn > r.DueOn,
            r.CreatedAt,
            r.ClosedAt,
            r.CancelReason,
            r.Revision,
            [.. r.Assignees.OrderBy(static a => a.Part).ThenBy(a => NameOf(names, a.UserId).FullName, StringComparer.CurrentCulture).Select(a => PartOf(r, a))],
            [.. moved[r.Id].Select(c => new ResolutionDueChangeDto(c.PreviousDueOn, c.DueOn, c.Reason, NameOf(names, c.UserId), c.ChangedAt))],
            view.MayDelegate(r),
            view.MayDecide(r),
            view.MayChange(r),
            ResolutionDays.Of(r, today, calendar),
            r.RequiresSignature,
            [.. signed[r.Id].Select(s => new ResolutionSignatureDto(s.Id, s.SignedAt, s.Wording == r.Wording))],
            [.. watched[r.Id].Select(c => new ResolutionControlChangeDto(c.IsControlled, c.Reason, NameOf(names, c.UserId), c.ChangedAt))],
            view.MaySign(r)));
    }

    /// <summary>
    /// How deep each resolution stands among those shown.
    /// </summary>
    /// <param name="shown">The resolutions, each one after the one it stands under.</param>
    /// <returns>The levels, from 0.</returns>
    private static Dictionary<Guid, int> LevelsOf(List<Resolution> shown)
    {
        Dictionary<Guid, int> levels = [];
        foreach (var resolution in shown)
        {
            levels[resolution.Id] = resolution.ParentId is { } parent && levels.TryGetValue(parent, out var above) ? above + 1 : 0;
        }

        return levels;
    }

    /// <summary>
    /// Names a person.
    /// </summary>
    /// <param name="names">The people who were read.</param>
    /// <param name="id">The person.</param>
    /// <returns>Their name, empty when the profile is gone.</returns>
    private static UserRefDto NameOf(Dictionary<Guid, UserRefDto> names, Guid id) => names.GetValueOrDefault(id) ?? new UserRefDto(id, string.Empty, null);

    /// <summary>
    /// Reads the documents the reports name, those the reader sees, with the titles they were sent.
    /// </summary>
    /// <param name="shown">The resolutions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents by their identifiers.</returns>
    private async Task<Dictionary<Guid, ResolutionAnswerDto>> GetAnswersAsync(List<Resolution> shown, CancellationToken cancellationToken)
    {
        var ids = shown.SelectMany(static r => r.Assignees).SelectMany(static a => a.Answers).Select(static a => a.DocumentId).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(d => ids.Contains(d.Id)), cancellationToken);
        return await visible
            .Select(d => new ResolutionAnswerDto(d.Id, d.RegistrationNumber, withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title))
            .ToDictionaryAsync(static d => d.DocumentId, cancellationToken);
    }
}
