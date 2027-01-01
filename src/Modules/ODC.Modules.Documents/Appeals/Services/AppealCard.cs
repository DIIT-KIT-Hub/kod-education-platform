using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Describes one appeal as the user reads it (scoped): without the applicant and what was written about them when those are
/// not theirs to read, and with the title of a document only when they see the document.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="names">Names people, units and topics.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealCard(OrganizationDbContext db, AppealDesk desk, AppealNames names, DocumentVisibility visibility, TimeProvider timeProvider)
{
    /// <summary>
    /// Describes an appeal.
    /// </summary>
    /// <param name="reader">What the user reads.</param>
    /// <param name="appeal">The appeal with its timeline and received documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The card.</returns>
    public async Task<AppealDto> DescribeAsync(AppealReader reader, Appeal appeal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(appeal);
        var now = timeProvider.GetUtcNow();
        var calendar = await desk.GetCalendarAsync(cancellationToken);
        var latest = AppealDeadlines.LongestOf(appeal.Kind, appeal.ReceivedOn, calendar);
        var redirectBy = AppealDeadlines.RedirectBy(appeal.Kind, appeal.ReceivedOn, calendar);
        var previous = appeal.PreviousAppealId is { } earlier
            ? await reader.Visible(db.Appeals.AsNoTracking()).Where(a => a.Id == earlier).Select(static a => new AppealRefDto(a.Id, a.Index)).FirstOrDefaultAsync(cancellationToken)
            : null;
        var isShown = reader.SeesApplicant(appeal);
        var people = await names.GetPeopleAsync(
            appeal.Actions.Select(static a => a.ActorId).Append(appeal.RegisteredById).Append(appeal.ExecutorId).OfType<Guid>(),
            cancellationToken);
        var units = await names.GetUnitsAsync([appeal.RegistrationUnitId, appeal.ResponsibleUnitId], cancellationToken);
        var topics = await names.GetTopicsAsync(appeal.TopicId is { } id ? [id] : [], cancellationToken);
        var answer = appeal.AnswerDocumentId;
        var (documents, annulled) = await GetDocumentsAsync(appeal.Files.Select(static f => f.DocumentId).Append(answer ?? Guid.Empty), cancellationToken);
        var answered = answer is { } answerId ? documents.GetValueOrDefault(answerId) : null;
        return new AppealDto(
            appeal.Id,
            appeal.Index,
            appeal.RegisteredOn,
            AppealNames.NameOf(people, appeal.RegisteredById),
            appeal.Kind,
            appeal.Way,
            appeal.ForwardedBy,
            appeal.ForwardedNumber,
            appeal.ReceivedOn,
            appeal.ReceivedAt,
            appeal.IsCollective,
            appeal.IsRepeated,
            appeal.IsAnonymous,
            appeal.IsSimple,
            appeal.IsUrgent,
            appeal.IsControlled,
            appeal.Subject,
            appeal.TopicId is { } topic ? topics.GetValueOrDefault(topic) : null,
            units.GetValueOrDefault(appeal.RegistrationUnitId) ?? new UnitRefDto(appeal.RegistrationUnitId, string.Empty),
            units.GetValueOrDefault(appeal.ResponsibleUnitId) ?? new UnitRefDto(appeal.ResponsibleUnitId, string.Empty),
            appeal.ExecutorId is { } executor ? AppealNames.NameOf(people, executor) : null,
            isShown && !appeal.IsAnonymous && appeal.ErasedAt is null
                ? new AppealApplicantDto(appeal.ApplicantName ?? string.Empty, appeal.ApplicantAddress, appeal.ApplicantPhone, appeal.ApplicantEmail, appeal.SocialCategory)
                : null,
            isShown ? appeal.Summary : null,
            !isShown,
            appeal.State,
            appeal.Outcome,
            appeal.DueOn,
            appeal.DueAt,
            calendar.IsWorking(appeal.DueOn) ? null : calendar.OnOrBefore(appeal.DueOn),
            appeal.IsOverdue(now),
            appeal.InformedOn,
            appeal.ExtensionGround,
            appeal.ExtensionDecidedBy,
            (appeal.ReturnReason ?? appeal.ReturnPlanned) is { } reason ? new AppealReturnDto(reason, AppealDeadlines.ReturnBy(reason, appeal.ReceivedOn), appeal.ReturnedOn) : null,
            SetAsideOf(appeal),
            previous,
            appeal.RedirectedTo,
            appeal.RedirectedOn,
            appeal.RedirectInformedOn,
            appeal.AnsweredOn,
            appeal.IsInTime,
            appeal.FinishBy,
            appeal.ClosedAt,
            appeal.ErasedAt,
            answered,
            [.. appeal.Files.OrderBy(static f => f.LinkedAt).Select(f => documents.GetValueOrDefault(f.DocumentId)).OfType<AppealDocumentDto>()],
            [.. appeal.Actions.OrderBy(static a => a.At).ThenBy(static a => a.Kind).ThenBy(static a => a.Id).Select(a => new AppealActionDto(a.Id, a.Kind, a.ActorId is { } actor ? AppealNames.NameOf(people, actor) : null, a.At, isShown ? a.Note : null, a.Day))],
            appeal.Revision,
            RightsOf(reader, appeal, answer is { } given && annulled.Contains(given), latest, redirectBy, now));
    }

    /// <summary>
    /// Why an appeal is not considered.
    /// </summary>
    /// <param name="appeal">The appeal.</param>
    /// <returns>The decision; nothing for one that is considered.</returns>
    private static AppealSetAsideDto? SetAsideOf(Appeal appeal)
    {
        // An anonymous one registered before the cabinet kept the reason has none written down.
        var reason = appeal.SetAsideReason ?? (appeal.IsAnonymous ? AppealSetAsideReason.Anonymous : null);
        return reason is { } known ? new AppealSetAsideDto(known, appeal.SetAsideDecidedBy, appeal.SetAsideDecidedOn, appeal.SetAsideInformedOn) : null;
    }

    /// <summary>
    /// What the user may do with an appeal now.
    /// </summary>
    /// <param name="reader">What the user reads.</param>
    /// <param name="appeal">The appeal.</param>
    /// <param name="isAnswerAnnulled">Whether its answer was annulled since: it is not closed by that one (review R16-09).</param>
    /// <param name="latest">The last day its deadline may be extended to.</param>
    /// <param name="redirectBy">The last day it is sent on in time.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The rights.</returns>
    private static AppealRightsDto RightsOf(AppealReader reader, Appeal appeal, bool isAnswerAnnulled, DateOnly latest, DateOnly redirectBy, DateTimeOffset now)
    {
        var manages = reader.Manages(appeal);
        var works = manages && appeal.IsOpen;
        var isFree = appeal.AnswerDocumentId is null;
        var isExtendable = works && appeal.IsExtendable && appeal.DueOn < latest;
        var isPetition = works && appeal.Kind != AppealKind.InformationRequest;
        return new AppealRightsDto(
            works,
            isExtendable ? latest : null,
            isExtendable ? appeal.LastNoticeDay : null,
            isPetition && appeal.DueOn > DeadlineRules.DayOf(now) ? appeal.DueOn.AddDays(-1) : null,
            isPetition && isFree ? AppealDeadlines.ReturnBy(AppealReturnReason.Improper, appeal.ReceivedOn) : null,
            isPetition && isFree ? AppealDeadlines.ReturnBy(AppealReturnReason.MissingData, appeal.ReceivedOn) : null,
            isPetition && isFree,
            works && isFree ? redirectBy : null,
            appeal.IsOpen && (manages || reader.CarriesOut(appeal)),
            manages && !isAnswerAnnulled && (appeal.State == AppealState.Answered || (works && isFree)),
            manages && !appeal.IsOpen && !appeal.IsAnonymous && appeal.ErasedAt is null,
            manages && appeal.ErasedAt is null,
            manages && appeal.ClosedAt is not null && appeal.ErasedAt is null && !appeal.IsAnonymous);
    }

    /// <summary>
    /// Describes the documents of an appeal: one the user does not see gives its number and state, never its title.
    /// </summary>
    /// <param name="ids">The documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents by identifier, and which of them are annulled: by the moment of the annulment, as the closing
    /// asks it, since an annulled document that went to the archive has the state of an archived one.</returns>
    private async Task<(Dictionary<Guid, AppealDocumentDto> Documents, HashSet<Guid> Annulled)> GetDocumentsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        var titles = await (await visibility.FindAmongAsync(wanted, cancellationToken))
            .Select(static d => new { d.Id, Title = d.SentVersion != null ? d.SentVersion.Title : d.Title })
            .ToDictionaryAsync(static d => d.Id, static d => d.Title, cancellationToken);
        var documents = await db.Documents.AsNoTracking()
            .Where(d => wanted.Contains(d.Id))
            .Select(static d => new { d.Id, d.RegistrationNumber, d.Status, d.CompletedAt, IsAnnulled = d.AnnulledAt != null })
            .ToListAsync(cancellationToken);
        return (
            documents.ToDictionary(
                static d => d.Id,
                d => new AppealDocumentDto(d.Id, d.RegistrationNumber, titles.GetValueOrDefault(d.Id), d.Status, d.CompletedAt, titles.ContainsKey(d.Id))),
            [.. documents.Where(static d => d.IsAnnulled).Select(static d => d.Id)]);
    }
}
