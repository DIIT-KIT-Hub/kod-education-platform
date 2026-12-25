using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Documents.Domain;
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
        var latest = AppealDeadlines.LongestOf(appeal.Kind, appeal.ReceivedOn, appeal.RegisteredOn, calendar);
        var redirectBy = AppealDeadlines.RedirectBy(appeal.Kind, appeal.ReceivedOn, calendar);
        var isShown = reader.SeesApplicant(appeal);
        var people = await names.GetPeopleAsync(
            appeal.Actions.Select(static a => a.ActorId).Append(appeal.RegisteredById).Append(appeal.ExecutorId).OfType<Guid>(),
            cancellationToken);
        var units = await names.GetUnitsAsync([appeal.RegistrationUnitId, appeal.ResponsibleUnitId], cancellationToken);
        var topics = await names.GetTopicsAsync(appeal.TopicId is { } id ? [id] : [], cancellationToken);
        var documents = await GetDocumentsAsync(appeal.Files.Select(static f => f.DocumentId).Append(appeal.AnswerDocumentId ?? Guid.Empty), cancellationToken);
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
            appeal.IsOverdue(now),
            appeal.InformedOn,
            appeal.RedirectedTo,
            appeal.RedirectedOn,
            appeal.AnsweredOn,
            appeal.FulfilledAt is { } fulfilled ? fulfilled <= appeal.DueAt : null,
            appeal.ClosedAt,
            appeal.ErasedAt,
            appeal.AnswerDocumentId is { } answer ? documents.GetValueOrDefault(answer) : null,
            [.. appeal.Files.OrderBy(static f => f.LinkedAt).Select(f => documents.GetValueOrDefault(f.DocumentId)).OfType<AppealDocumentDto>()],
            [.. appeal.Actions.OrderBy(static a => a.At).ThenBy(static a => a.Kind).ThenBy(static a => a.Id).Select(a => new AppealActionDto(a.Id, a.Kind, a.ActorId is { } actor ? AppealNames.NameOf(people, actor) : null, a.At, isShown ? a.Note : null, a.Day))],
            appeal.Revision,
            RightsOf(reader, appeal, latest, redirectBy, now));
    }

    /// <summary>
    /// What the user may do with an appeal now.
    /// </summary>
    /// <param name="reader">What the user reads.</param>
    /// <param name="appeal">The appeal.</param>
    /// <param name="latest">The last day its deadline may be extended to.</param>
    /// <param name="redirectBy">The last day it may be sent on.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The rights.</returns>
    private static AppealRightsDto RightsOf(AppealReader reader, Appeal appeal, DateOnly latest, DateOnly redirectBy, DateTimeOffset now)
    {
        var manages = reader.Manages(appeal);
        var works = manages && appeal.IsOpen;
        var isFree = appeal.AnswerDocumentId is null;
        return new AppealRightsDto(
            works,
            works && !appeal.IsOverdue(now) && appeal.DueOn < latest ? latest : null,
            works && isFree ? redirectBy : null,
            appeal.IsOpen && (manages || reader.CarriesOut(appeal)),
            manages && (appeal.State == AppealState.Answered || (works && isFree)),
            manages && !appeal.IsOpen && appeal.State != AppealState.NotConsidered && appeal.ErasedAt is null,
            manages && appeal.ErasedAt is null,
            manages && appeal.ClosedAt is not null && appeal.ErasedAt is null && !appeal.IsAnonymous);
    }

    /// <summary>
    /// Describes the documents of an appeal: one the user does not see gives its number and state, never its title.
    /// </summary>
    /// <param name="ids">The documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents by identifier.</returns>
    private async Task<Dictionary<Guid, AppealDocumentDto>> GetDocumentsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        var titles = await (await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(d => wanted.Contains(d.Id)), cancellationToken))
            .Select(static d => new { d.Id, Title = d.SentVersion != null ? d.SentVersion.Title : d.Title })
            .ToDictionaryAsync(static d => d.Id, static d => d.Title, cancellationToken);
        var documents = await db.Documents.AsNoTracking()
            .Where(d => wanted.Contains(d.Id))
            .Select(static d => new { d.Id, d.RegistrationNumber, d.Status, d.CompletedAt })
            .ToListAsync(cancellationToken);
        return documents.ToDictionary(
            static d => d.Id,
            d => new AppealDocumentDto(d.Id, d.RegistrationNumber, titles.GetValueOrDefault(d.Id), d.Status, d.CompletedAt, titles.ContainsKey(d.Id)));
    }
}
