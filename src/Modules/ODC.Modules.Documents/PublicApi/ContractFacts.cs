using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// Tells the other modules of contracts.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ContractFacts(OrganizationDbContext db) : IContractFacts
{
    /// <inheritdoc />
    public async Task<ContractFactsDto?> GetInForceAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var contract = await ContractStates.InForce(db.ContractTerms.AsNoTracking())
            .Where(t => t.DocumentId == documentId && t.Document!.DocumentType!.IsContract)
            .Select(static t => new { t.Document!.RegistrationNumber, t.Document.Title, t.EndsOn, t.NoticeOn, t.ResponsibleId, t.Document.AuthorId })
            .FirstOrDefaultAsync(cancellationToken);
        if (contract is null)
        {
            return null;
        }

        // Whoever left the organization keeps no contract of it.
        var keepers = await db.Members.AsNoTracking()
            .Where(m => (m.Id == contract.AuthorId || m.Id == contract.ResponsibleId) && m.IsActive && m.Positions.Any())
            .Select(static m => m.Id)
            .ToListAsync(cancellationToken);
        var told = await FindToldOfDisagreementsAsync(documentId, keepers, cancellationToken);
        return new ContractFactsDto(contract.RegistrationNumber, contract.Title, contract.EndsOn, contract.NoticeOn, keepers, told);
    }

    /// <summary>
    /// Finds who of the keepers sees an unsettled protocol of disagreements as its author or as a participant it was sent to with
    /// its link. Nobody is signed in here, so whoever sees it on another ground (their unit's documents) is not counted: they are
    /// told too little rather than too much.
    /// </summary>
    /// <param name="documentId">The contract's document.</param>
    /// <param name="keepers">The keepers.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private async Task<List<Guid>> FindToldOfDisagreementsAsync(Guid documentId, List<Guid> keepers, CancellationToken cancellationToken)
    {
        var documents = db.Documents.AsNoTracking();
        var protocols = ContractDisagreements.Unsettled(db.DocumentLinks.AsNoTracking(), documents)
            .Where(l => l.ToId == documentId)
            .Join(documents, static l => l.FromId, static d => d.Id, static (l, d) => new
            {
                d.Id,
                d.AuthorId,
                IsSent = d.Status == DocumentStatus.InSigning || l.CreatedAt <= d.SubmittedAt,
            });
        var authors = await protocols.Where(p => keepers.Contains(p.AuthorId)).Select(static p => p.AuthorId).ToListAsync(cancellationToken);
        var sent = protocols.Where(static p => p.IsSent).Select(static p => p.Id);
        var participants = await DocumentVisibility.SentRoutes(db)
            .Where(s => keepers.Contains(s.UserId) && sent.Contains(s.DocumentId))
            .Select(static s => s.UserId)
            .ToListAsync(cancellationToken);
        return [.. authors.Union(participants)];
    }
}
