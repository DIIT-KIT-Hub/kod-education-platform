using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Comments.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Modules.Organizations.Contracts.Dtos;
using ODC.Modules.Organizations.Contracts.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// The Documents module's answers to other modules: where a document's signing stands (notifications) and how many
/// documents the organization has (the card of the organization).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DocumentFacts(OrganizationDbContext db, TimeProvider timeProvider) : IDocumentFacts, IOrganizationContent
{
    /// <inheritdoc />
    public async Task<DocumentSigningFactsDto?> GetSigningAsync(Guid documentId, CancellationToken cancellationToken)
    {
        // A document with annexes waits for whoever any of its documents waits for.
        if (await DocumentPackages.ReadAsync(db, db.Documents.AsNoTracking().Include(static d => d.Signers), documentId, cancellationToken) is not { } package)
        {
            return null;
        }

        var document = package.Main;
        var stage = document.Status switch
        {
            DocumentStatus.InSigning => DocumentSigningStage.InSigning,
            DocumentStatus.Signed => DocumentSigningStage.Signed,
            DocumentStatus.Approved => DocumentSigningStage.Approved,
            DocumentStatus.Rejected => DocumentSigningStage.Rejected,
            DocumentStatus.Annulled => DocumentSigningStage.Annulled,
            _ => DocumentSigningStage.Other,
        };

        // Only who sees the document is told of it (review R2-T02): a former member without a position here sees only
        // the routes a member put them on after they left (DocumentVisibility), never what they authored or signed as a
        // member.
        var departures = await GetDeparturesAsync([document.AuthorId, .. document.Signers.Select(static s => s.UserId)], cancellationToken);
        var present = document.Signers.Where(s => !departures.TryGetValue(s.UserId, out var left) || s.AdmittedAt > left).ToList();
        List<Guid> Awaiting(ParticipantRole role) => [.. present.Where(s => package.IsAwaiting(s.UserId, role)).Select(static s => s.UserId)];
        var rejection = document.Status == DocumentStatus.Rejected
            ? package.Documents.SelectMany(static d => d.Signers).Where(static s => s.Status == SignerStatus.Rejected).MaxBy(static s => s.DecidedAt)?.Comment
                ?? document.InvitedSigners.FirstOrDefault(static i => i.Status == SignerStatus.Rejected)?.Comment
            : null;
        return new DocumentSigningFactsDto(
            document.Id,
            document.RegistrationNumber,
            document.Title,
            document.Description,
            stage,
            document.AuthorId,
            Awaiting(ParticipantRole.Sign),
            Awaiting(ParticipantRole.Approve),
            Awaiting(ParticipantRole.Acknowledge),
            [.. present.Where(static s => s.Status == SignerStatus.Informed).Select(static s => s.UserId)],
            document.SubmittedAt,
            document.CompletedAt,
            rejection,
            !departures.ContainsKey(document.AuthorId),
            await GetSubstitutesAsync([.. present.Where(s => package.IsAwaiting(s.UserId, s.Role)).Select(static s => s.UserId)], cancellationToken),
            Awaiting(ParticipantRole.Seal),
            [.. present.Where(static s => s.Status != SignerStatus.Superseded).Select(static s => s.UserId)]);
    }

    /// <inheritdoc />
    public async Task<DocumentCommentFactsDto?> GetCommentAsync(Guid documentId, Guid commentId, CancellationToken cancellationToken)
    {
        var written = await db.DocumentComments.AsNoTracking()
            .Where(c => c.Id == commentId && c.DocumentId == documentId && c.DeletedAt == null)
            .Select(static c => (DateTimeOffset?)c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        var document = await db.Documents.AsNoTracking()
            .Where(d => d.Id == documentId)
            .Select(static d => new { d.RegistrationNumber, d.Title, d.AuthorId, SentTitle = d.SentVersion != null ? d.SentVersion.Title : d.Title })
            .FirstOrDefaultAsync(cancellationToken);
        if (written is not { } moment || document is null)
        {
            return null;
        }

        // Those the document reached (DocumentVisibility) who also read this comment: it was written since they were put on
        // the route, and one who left the organization was put on it after that.
        var author = document.AuthorId;
        var addressees = await DocumentVisibility.SentRoutes(db)
            .Where(s => s.DocumentId == documentId && s.UserId != author && s.AdmittedAt <= moment)
            .Select(static s => new { s.UserId, s.AdmittedAt })
            .ToListAsync(cancellationToken);
        var departures = await GetDeparturesAsync([author, .. addressees.Select(static s => s.UserId)], cancellationToken);
        var participants = addressees
            .Where(s => !departures.TryGetValue(s.UserId, out var left) || s.AdmittedAt > left)
            .Select(static s => s.UserId)
            .Distinct()
            .ToList();
        return new DocumentCommentFactsDto(document.RegistrationNumber, document.Title, departures.ContainsKey(author) ? null : author, document.SentTitle, participants);
    }

    /// <inheritdoc />
    public async Task<DocumentDeadlineFactsDto?> GetDeadlineAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (await DocumentPackages.ReadAsync(db, db.Documents.AsNoTracking().Include(static d => d.Signers), documentId, cancellationToken) is not { } package)
        {
            return null;
        }

        // Only who sees the document is reminded of it, like in GetSigningAsync.
        var document = package.Main;
        var departures = await GetDeparturesAsync([document.AuthorId, .. document.Signers.Select(static s => s.UserId)], cancellationToken);
        var waiting = document.Signers
            .Where(s => package.IsAwaiting(s.UserId, s.Role) && (!departures.TryGetValue(s.UserId, out var left) || s.AdmittedAt > left))
            .Select(static s => s.UserId)
            .ToList();
        return new DocumentDeadlineFactsDto(document.RegistrationNumber, document.Title, document.AuthorId, !departures.ContainsKey(document.AuthorId), package.CurrentDueAt, waiting, await GetSubstitutesAsync(waiting, cancellationToken));
    }

    /// <inheritdoc />
    public Task<string?> GetDeadlineReasonAsync(Guid documentId, Guid changeId, CancellationToken cancellationToken)
        => db.DocumentDeadlineChanges.AsNoTracking()
            .Where(c => c.Id == changeId && c.DocumentId == documentId)
            .Select(static c => c.Reason)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ContentCountDto>> CountAsync(CancellationToken cancellationToken)
    {
        var byStatus = await db.Documents.AsNoTracking()
            .GroupBy(static d => d.Status)
            .Select(static g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        // Only signatures the server verified (an earlier version also kept unverified ones).
        var signedFiles = await db.SignedFiles.AsNoTracking().CountAsync(static f => f.Check != null, cancellationToken);
        return
        [
            new ContentCountDto(ContentKind.Documents, byStatus.Sum(static s => s.Count), byStatus.ToDictionary(static s => s.Key.ToString(), static s => s.Count)),
            new ContentCountDto(ContentKind.SignedFiles, signedFiles, null),
        ];
    }

    /// <summary>
    /// Who stands in today for the people a document waits for.
    /// </summary>
    /// <param name="waiting">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The substitutes.</returns>
    private async Task<List<DocumentSubstituteDto>> GetSubstitutesAsync(List<Guid> waiting, CancellationToken cancellationToken)
        => waiting.Count == 0
            ? []
            : await ActiveAbsences.On(db, DeadlineRules.DayOf(timeProvider.GetUtcNow()))
                .Where(a => waiting.Contains(a.MemberId))
                .Select(static a => new DocumentSubstituteDto(a.MemberId, a.SubstituteId))
                .ToListAsync(cancellationToken);

    /// <summary>
    /// The people among the given who left the organization and work here no more (no position), with the moment they
    /// left: they act here only as guests.
    /// </summary>
    /// <param name="people">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>When each of them left.</returns>
    private Task<Dictionary<Guid, DateTimeOffset>> GetDeparturesAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
        => db.Members.AsNoTracking()
            .Where(m => people.Contains(m.Id) && m.LeftAt != null && !m.Positions.Any())
            .Select(static m => new { m.Id, m.LeftAt })
            .ToDictionaryAsync(static m => m.Id, static m => m.LeftAt!.Value, cancellationToken);
}
