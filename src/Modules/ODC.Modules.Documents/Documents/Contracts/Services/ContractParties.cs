using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// Which supplementary agreements were completed by the parties of their contract (review R2-E01): a memo its author approved
/// alone changes no contract, whatever it is linked as. The parties of a contract are those whose signatures and seals stand
/// on it, or, when nobody signed it, those who approved it; one without any, an imported one too, has nobody to agree.
/// </summary>
internal static class ContractParties
{
    /// <summary>
    /// Finds the agreements every party of the contract completed too.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="contractId">The contract's document.</param>
    /// <param name="agreements">The completed agreements.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their identifiers.</returns>
    public static async Task<IReadOnlySet<Guid>> FindAgreedAsync(OrganizationDbContext db, Guid contractId, IReadOnlyCollection<Guid> agreements, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(agreements);
        if (agreements.Count == 0)
        {
            return new HashSet<Guid>();
        }

        List<Guid> documents = [contractId, .. agreements];
        var steps = await db.DocumentSigners.AsNoTracking()
            .Where(s => documents.Contains(s.DocumentId)
                && ((s.Role == ParticipantRole.Sign && s.Status == SignerStatus.Signed) || (s.Role == ParticipantRole.Approve && s.Status == SignerStatus.Approved)))
            .Select(static s => new { s.DocumentId, s.UserId, IsSigned = s.Role == ParticipantRole.Sign })
            .ToListAsync(cancellationToken);
        var invited = await db.Set<InvitedSigner>().AsNoTracking()
            .Where(i => documents.Contains(i.DocumentId) && i.Status == SignerStatus.Signed)
            .Select(static i => new { i.DocumentId, i.TaxNumber, i.Edrpou })
            .ToListAsync(cancellationToken);
        var seals = await db.DocumentSignatures.AsNoTracking()
            .Where(s => documents.Contains(s.DocumentId) && s.Kind == SignatureKind.Seal)
            .Select(static s => new { s.DocumentId, s.OrganizationCode })
            .ToListAsync(cancellationToken);

        var signers = steps.FindAll(s => s.DocumentId == contractId && s.IsSigned);
        var guests = invited.FindAll(i => i.DocumentId == contractId);
        var sealing = seals.FindAll(s => s.DocumentId == contractId);
        var isSigned = signers.Count + guests.Count + sealing.Count > 0;
        var approvers = isSigned ? [] : steps.FindAll(s => s.DocumentId == contractId);
        return isSigned || approvers.Count > 0 ? agreements.Where(IsAgreed).ToHashSet() : new HashSet<Guid>();

        // Whoever signed the contract signs the agreement; an organization is known by its code, whoever signs for it.
        bool IsAgreed(Guid agreement)
            => signers.TrueForAll(p => steps.Exists(s => s.DocumentId == agreement && s.IsSigned && s.UserId == p.UserId))
                && approvers.TrueForAll(p => steps.Exists(s => s.DocumentId == agreement && s.UserId == p.UserId))
                && sealing.TrueForAll(p => p.OrganizationCode is not null && seals.Exists(s => s.DocumentId == agreement && s.OrganizationCode == p.OrganizationCode))
                && guests.TrueForAll(p => invited.Exists(i => i.DocumentId == agreement && IsSame(p.Edrpou, p.TaxNumber, i.Edrpou, i.TaxNumber)));
    }

    /// <summary>
    /// Whether two invited people stand for one party: the same organization, or without one the same person.
    /// </summary>
    /// <param name="edrpou">The code of the organization on the contract.</param>
    /// <param name="taxNumber">The taxpayer number on the contract.</param>
    /// <param name="otherEdrpou">The code of the organization on the agreement.</param>
    /// <param name="otherTaxNumber">The taxpayer number on the agreement.</param>
    /// <returns>Whether they do.</returns>
    private static bool IsSame(string? edrpou, string? taxNumber, string? otherEdrpou, string? otherTaxNumber)
        => edrpou is null ? taxNumber is not null && taxNumber == otherTaxNumber : edrpou == otherEdrpou;
}
