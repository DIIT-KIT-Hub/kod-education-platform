using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts;
using ODC.Modules.Documents.Domain;
using ODC.Modules.Documents.Persistence;
using ODC.Modules.Organizations.Contracts;
using ODC.Platform.Infrastructure.Persistence;

namespace ODC.Modules.Documents;

/// <summary>
/// The Documents module's answers to other modules: where a document's signing stands (notifications) and how many
/// documents the organization has (the card of the organization).
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class DocumentFacts(OrganizationDbContext db) : IDocumentFacts, IOrganizationContent
{
    /// <inheritdoc />
    public async Task<DocumentSigningFactsDto?> GetSigningAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking().Include(static d => d.Signers).FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (document is null)
        {
            return null;
        }

        var stage = document.Status switch
        {
            DocumentStatus.InSigning => DocumentSigningStage.InSigning,
            DocumentStatus.Signed => DocumentSigningStage.Signed,
            DocumentStatus.Rejected => DocumentSigningStage.Rejected,
            _ => DocumentSigningStage.Other,
        };
        var awaiting = document.Signers.Where(s => document.IsAwaitingSignatureFrom(s.UserId)).Select(static s => s.UserId).ToList();
        var rejection = document.Status == DocumentStatus.Rejected
            ? document.Signers.Where(static s => s.Status == SignerStatus.Rejected).MaxBy(static s => s.DecidedAt)?.Comment
            : null;
        return new DocumentSigningFactsDto(document.Id, document.RegistrationNumber, document.Title, document.Description, stage, document.AuthorId, awaiting, document.SubmittedAt, document.CompletedAt, rejection);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ContentCountDto>> CountAsync(CancellationToken cancellationToken)
    {
        var byStatus = await db.Documents.AsNoTracking()
            .GroupBy(static d => d.Status)
            .Select(static g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return [new ContentCountDto(ContentKinds.Documents, byStatus.Sum(static s => s.Count), byStatus.ToDictionary(static s => s.Key.ToString(), static s => s.Count))];
    }
}
