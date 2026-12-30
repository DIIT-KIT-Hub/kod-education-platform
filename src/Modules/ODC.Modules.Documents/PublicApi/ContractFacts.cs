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
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// Tells the other modules of contracts.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (whose roles manage documents).</param>
internal sealed class ContractFacts(OrganizationDbContext db, Catalog catalog) : IContractFacts
{
    /// <summary>
    /// The most managers told of a contract whose keepers are gone.
    /// </summary>
    private const int MaxManagers = 20;

    /// <inheritdoc />
    public async Task<ContractFactsDto?> GetInForceAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var contract = await ContractStates.InForce(db.ContractTerms.AsNoTracking())
            .Where(t => t.DocumentId == documentId && t.Document!.DocumentType!.IsContract)
            .Select(static t => new { t.Document!.RegistrationNumber, t.Document.Title, t.EndsOn, t.NoticeOn, t.ResponsibleId, t.Document.AuthorId, t.Document.OrganizationUnitId })
            .FirstOrDefaultAsync(cancellationToken);
        if (contract is null)
        {
            return null;
        }

        // Whoever left the organization keeps no contract of it. With nobody left it is the business of whoever manages the
        // documents there, or its end would pass unnoticed (review R9-E10).
        var keepers = await db.Members.AsNoTracking()
            .Where(m => (m.Id == contract.AuthorId || m.Id == contract.ResponsibleId) && m.IsActive && m.Positions.Any())
            .Select(static m => m.Id)
            .ToListAsync(cancellationToken);
        if (keepers.Count == 0)
        {
            keepers = await FindManagersAsync(contract.OrganizationUnitId, cancellationToken);
        }

        var told = await FindToldOfDisagreementsAsync(documentId, keepers, cancellationToken);
        return new ContractFactsDto(contract.RegistrationNumber, contract.Title, contract.EndsOn, contract.NoticeOn, keepers, told);
    }

    /// <summary>
    /// Finds who manages the documents of a unit's organization and sees them.
    /// </summary>
    /// <param name="unitId">The unit of the contract's document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private async Task<List<Guid>> FindManagersAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var hierarchy = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
        var everything = await db.GetMemberIdsWithAsync(catalog, Permissions.Documents.ViewAll, cancellationToken);
        var organization = await db.GetMemberIdsWithAsync(catalog, Permissions.Documents.ViewOrganization, cancellationToken);
        var seeing = everything.Union(organization).ToHashSet();
        var positions = await PermissionPosition.FindAsync(db, catalog, Permissions.Documents.Manage, cancellationToken);
        return [.. PermissionPosition.Choose([.. positions.Where(p => seeing.Contains(p.UserId) && hierarchy.OrganizationsOf([p.UnitId]).Contains(unitId))], MaxManagers)];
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
