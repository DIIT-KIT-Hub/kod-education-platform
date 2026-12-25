using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Annulment.Dtos;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Annulment.Services;

/// <summary>
/// What the cards of a document and of the act that annuls it tell of each other (scoped).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who sees a document.</param>
internal sealed class AnnulmentCard(OrganizationDbContext db, DocumentService desk)
{
    /// <summary>
    /// Describes the annulment of a document; an annex tells that of its main document.
    /// </summary>
    /// <param name="document">A document the user sees.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The annulment, or <see langword="null"/> when none is under way and the document is in force.</returns>
    public async Task<DocumentAnnulmentDto?> DescribeAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var annulledAt = document.AnnulledAt;
        var actId = document.AnnulmentActId;
        if (document.PackageId is { } mainId)
        {
            actId = await db.Documents.AsNoTracking().Where(d => d.Id == mainId).Select(static d => d.AnnulmentActId).FirstOrDefaultAsync(cancellationToken);
        }

        if (actId is not { } id)
        {
            return annulledAt is null ? null : new DocumentAnnulmentDto(annulledAt, null, null, null, null, 0, 0);
        }

        var act = await db.Documents.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(static d => new
            {
                d.RegistrationNumber,
                d.AnnulmentGrounds,
                d.SubmittedAt,
                Parties = d.Signers.Count(static s => s.Status != SignerStatus.Superseded) + d.InvitedSigners.Count,
                Agreed = d.Signers.Count(static s => s.Status == SignerStatus.Signed || s.Status == SignerStatus.Approved)
                    + d.InvitedSigners.Count(static i => i.Status == SignerStatus.Signed),
            })
            .FirstAsync(cancellationToken);
        return new DocumentAnnulmentDto(
            annulledAt,
            await desk.IsVisibleAsync(id, cancellationToken) ? id : null,
            act.RegistrationNumber,
            act.AnnulmentGrounds,
            act.SubmittedAt,
            act.Agreed,
            act.Parties);
    }

    /// <summary>
    /// Names the document an act is about.
    /// </summary>
    /// <param name="document">A document the user sees.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document, or <see langword="null"/> when the given one is no act.</returns>
    public async Task<AnnulledByActDto?> FindOriginalAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.AnnulsDocumentId is not { } originalId)
        {
            return null;
        }

        var original = await db.Documents.AsNoTracking()
            .Where(d => d.Id == originalId)
            .Select(static d => new { d.RegistrationNumber, d.AnnulmentActId, d.AnnulledAt })
            .FirstOrDefaultAsync(cancellationToken);
        return original is null
            ? new AnnulledByActDto(null, null, document.Status is DocumentStatus.Signed or DocumentStatus.Approved)
            : new AnnulledByActDto(
                await desk.IsVisibleAsync(originalId, cancellationToken) ? originalId : null,
                original.RegistrationNumber,
                original.AnnulledAt is not null && original.AnnulmentActId == document.Id);
    }
}
