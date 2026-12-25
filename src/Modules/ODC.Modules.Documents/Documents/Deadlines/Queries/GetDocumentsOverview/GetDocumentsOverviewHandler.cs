using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Deadlines.Queries.GetDocumentsOverview;

/// <summary>
/// Counts what the register shows the user, narrowed to the units where a position of theirs grants
/// <c>documents.manage</c>: a query per figure, never one per document or person.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="accessScope">Where the user manages documents.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetDocumentsOverviewHandler(
    OrganizationDbContext db,
    DocumentVisibility visibility,
    IAccessScope accessScope,
    PositionDirectory directory,
    TimeProvider timeProvider) : IRequestHandler<GetDocumentsOverviewQuery, Result<DocumentsOverviewDto>>
{
    /// <summary>
    /// The period when none is asked for.
    /// </summary>
    public const int DefaultDays = 30;

    /// <summary>
    /// How many documents and people the lists hold.
    /// </summary>
    internal const int ListSize = 10;

    /// <summary>
    /// The periods the overview is made for.
    /// </summary>
    private static readonly int[] Periods = [DefaultDays, 90, 365];

    /// <inheritdoc />
    public async Task<Result<DocumentsOverviewDto>> HandleAsync(GetDocumentsOverviewQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Periods.Contains(request.Days))
        {
            return Error.Validation(Texts.T("Оберіть період: 30, 90 або 365 днів."));
        }

        var now = timeProvider.GetUtcNow();
        var managed = await FindManagedAsync(cancellationToken);
        var inWork = managed.Where(static d => d.Status == DocumentStatus.InSigning);
        var since = now.AddDays(-request.Days);
        var finished = managed.Where(d => d.CompletedAt >= since && d.SubmittedAt != null
            && (d.Status == DocumentStatus.Signed
                || d.Status == DocumentStatus.Approved
                || d.Status == DocumentStatus.Annulled
                || d.ArchivedFrom == DocumentStatus.Signed
                || d.ArchivedFrom == DocumentStatus.Approved
                || d.ArchivedFrom == DocumentStatus.Annulled));

        var finishedCount = await finished.CountAsync(cancellationToken);
        var all = db.Documents;
        var average = await finished.AverageAsync(static d => (double?)(d.CompletedAt!.Value - d.SubmittedAt!.Value).TotalSeconds, cancellationToken);
        return new DocumentsOverviewDto(
            request.Days,
            await inWork.CountAsync(cancellationToken),
            await inWork.CountAsync(
                d => d.Signers.Any(s => s.Status == SignerStatus.Pending && s.DueAt < now)
                    || d.InvitedSigners.Any(i => i.Status == SignerStatus.Pending && i.DueAt < now)
                    || all.Any(a => a.PackageId == d.Id && a.Signers.Any(s => s.Status == SignerStatus.Pending && s.DueAt < now)),
                cancellationToken),
            finishedCount,
            average,
            await GetMedianAsync(finished, finishedCount, cancellationToken),
            await FindLongestWaitingAsync(inWork, cancellationToken),
            await FindMostOverdueAsync(inWork, now, cancellationToken));
    }

    /// <summary>
    /// The middle of the times the finished documents took: of an even number of them, the mean of the two in the middle.
    /// </summary>
    /// <param name="finished">The finished documents.</param>
    /// <param name="count">How many there are.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The median in seconds, or <see langword="null"/> without documents.</returns>
    private static async Task<double?> GetMedianAsync(IQueryable<Document> finished, int count, CancellationToken cancellationToken)
    {
        if (count == 0)
        {
            return null;
        }

        var middle = await finished
            .Select(static d => (d.CompletedAt!.Value - d.SubmittedAt!.Value).TotalSeconds)
            .OrderBy(static seconds => seconds)
            .Skip((count - 1) / 2)
            .Take(count % 2 == 0 ? 2 : 1)
            .ToListAsync(cancellationToken);

        // Fewer documents than were counted a moment ago (one was deleted meanwhile) may leave nothing in the middle.
        return middle.Count == 0 ? null : middle.Average();
    }

    /// <summary>
    /// The documents the user sees in the units where they manage documents; one with annexes is one document.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query.</returns>
    private async Task<IQueryable<Document>> FindManagedAsync(CancellationToken cancellationToken)
    {
        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(static d => d.PackageId == null), cancellationToken);
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken);
        if (scope.Units is not { } managed)
        {
            return documents;
        }

        var units = managed.ToList();
        return documents.Where(d => units.Contains(d.OrganizationUnitId));
    }

    /// <summary>
    /// The documents that wait the longest on their present stage, with whom they wait for.
    /// </summary>
    /// <param name="inWork">The documents on their routes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents, the longest first.</returns>
    private async Task<IReadOnlyList<WaitingDocumentDto>> FindLongestWaitingAsync(IQueryable<Document> inWork, CancellationToken cancellationToken)
    {
        // Only the participants of the present stage have the moment it opened; a document sent before these moments were
        // kept waits since its sending. One everybody signed may still wait for the signatures under its annexes.
        var all = db.Documents;
        var documents = await inWork
            .Select(d => new
            {
                d.Id,
                d.RegistrationNumber,
                d.Title,
                Since = d.Signers.Where(static s => s.Status == SignerStatus.Pending).Select(static s => s.WaitingSince)
                    .Concat(d.InvitedSigners.Where(static i => i.Status == SignerStatus.Pending).Select(static i => i.WaitingSince))
                    .Min()
                    ?? all.Where(a => a.PackageId == d.Id).SelectMany(static a => a.Signers).Where(static s => s.Status == SignerStatus.Pending).Min(static s => s.WaitingSince)
                    ?? d.SubmittedAt,
                DueAt = d.Signers.Where(static s => s.Status == SignerStatus.Pending).Select(static s => s.DueAt)
                    .Concat(d.InvitedSigners.Where(static i => i.Status == SignerStatus.Pending).Select(static i => i.DueAt))
                    .Min()
                    ?? all.Where(a => a.PackageId == d.Id).SelectMany(static a => a.Signers).Where(static s => s.Status == SignerStatus.Pending).Min(static s => s.DueAt),
            })
            .OrderBy(static d => d.Since)
            .ThenBy(static d => d.Id)
            .Take(ListSize)
            .ToListAsync(cancellationToken);
        var ids = documents.ConvertAll(static d => d.Id);
        var pending = await db.DocumentSigners.AsNoTracking()
            .Where(s => s.Status == SignerStatus.Pending && s.Role != ParticipantRole.Inform && all.Any(d => d.Id == s.DocumentId && ids.Contains(d.PackageId ?? d.Id)))
            .OrderBy(static s => s.Order)
            .Select(s => new { DocumentId = all.Where(d => d.Id == s.DocumentId).Select(static d => d.PackageId ?? d.Id).First(), s.Stage, Person = new UserRefDto(s.UserId, s.User!.LastName + " " + s.User.FirstName, s.User.PhotoId) })
            .ToListAsync(cancellationToken);
        pending.AddRange(await db.Set<InvitedSigner>().AsNoTracking()
            .Where(i => i.Status == SignerStatus.Pending && ids.Contains(i.DocumentId))
            .OrderBy(static i => i.Order)
            .Select(static i => new { i.DocumentId, i.Stage, Person = new UserRefDto(i.Id, i.Name, null) })
            .ToListAsync(cancellationToken));
        var waiting = pending.ToLookup(static s => s.DocumentId);
        return documents.ConvertAll(d =>
        {
            var steps = waiting[d.Id].ToList();
            var stage = steps.Count == 0 ? 0 : steps.Min(static s => s.Stage);
            var people = steps.Where(s => s.Stage == stage).Select(static s => s.Person).DistinctBy(static p => p.Id).ToList();
            return new WaitingDocumentDto(d.Id, d.RegistrationNumber, d.Title, d.Since ?? timeProvider.GetUtcNow(), d.DueAt, people);
        });
    }

    /// <summary>
    /// The people the most of those documents wait for past the deadline.
    /// </summary>
    /// <param name="inWork">The documents on their routes.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people, the most overdue documents first.</returns>
    private async Task<IReadOnlyList<OverduePersonDto>> FindMostOverdueAsync(IQueryable<Document> inWork, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var all = db.Documents;
        var managed = inWork.Select(static d => d.Id);
        var counts = await db.DocumentSigners.AsNoTracking()
            .Where(s => s.Status == SignerStatus.Pending && s.DueAt < now)
            .Join(all, static s => s.DocumentId, static d => d.Id, static (s, d) => new { s.UserId, s.DueAt, PackageId = d.PackageId ?? d.Id })
            .Where(s => managed.Contains(s.PackageId))
            .GroupBy(static s => s.UserId)
            .Select(static g => new { UserId = g.Key, Count = g.Select(static s => s.PackageId).Distinct().Count(), Earliest = g.Min(static s => s.DueAt) })
            .OrderByDescending(static p => p.Count)
            .ThenBy(static p => p.Earliest)
            .ThenBy(static p => p.UserId)
            .Take(ListSize)
            .ToListAsync(cancellationToken);
        var ids = counts.ConvertAll(static p => p.UserId);
        var people = await db.Members.AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName, m.PhotoId))
            .ToDictionaryAsync(static m => m.Id, cancellationToken);
        var positions = await directory.GetPrimaryAsync(ids, cancellationToken);
        return counts
            .Where(p => people.ContainsKey(p.UserId))
            .Select(p => new OverduePersonDto(people[p.UserId], positions.GetValueOrDefault(p.UserId)?.InUnit, p.Count, p.Earliest!.Value))
            .ToList();
    }
}
