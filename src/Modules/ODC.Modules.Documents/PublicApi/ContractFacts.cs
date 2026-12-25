using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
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
        return new ContractFactsDto(contract.RegistrationNumber, contract.Title, contract.EndsOn, contract.NoticeOn, keepers);
    }
}
