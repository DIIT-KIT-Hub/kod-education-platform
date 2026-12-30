using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The legal holds in force (scoped): a hold on any document of a case, an annex too, holds the whole case.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class LegalHolds(OrganizationDbContext db)
{
    /// <summary>
    /// The error code of an action a hold forbids.
    /// </summary>
    public const string HeldCode = "legal_hold";

    /// <summary>
    /// The cases a hold in force covers.
    /// </summary>
    /// <returns>The identifiers of the cases.</returns>
    public IQueryable<Guid> HeldCases()
    {
        var holds = db.LegalHolds;
        var documents = db.Documents;
        return db.CaseFiles
            .Where(c => holds.Any(h => h.LiftedAt == null && (h.CaseFileId == c.Id || documents.Any(d => d.Id == h.DocumentId && d.CaseFileId == c.Id))))
            .Select(static c => c.Id);
    }

    /// <summary>
    /// The documents a hold in force covers: by the case they lie in, or one placed on any document of their package.
    /// </summary>
    /// <returns>The identifiers of the documents.</returns>
    public IQueryable<Guid> HeldDocuments()
    {
        var cases = HeldCases();
        var documents = db.Documents;
        var packages = db.LegalHolds
            .Where(static h => h.LiftedAt == null && h.DocumentId != null)
            .Join(documents, static h => h.DocumentId!.Value, static d => d.Id, static (h, d) => d.PackageId ?? d.Id);
        return documents
            .Where(d => (d.CaseFileId != null && cases.Contains(d.CaseFileId.Value)) || packages.Contains(d.PackageId ?? d.Id))
            .Select(static d => d.Id);
    }

    /// <summary>
    /// Finds a hold that forbids to destroy any of the cases.
    /// </summary>
    /// <param name="caseIds">The cases.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal naming the case, or <see langword="null"/>.</returns>
    public async Task<Error?> FindRefusalAsync(IReadOnlyCollection<Guid> caseIds, CancellationToken cancellationToken)
    {
        var held = HeldCases();
        var found = await db.CaseFiles.AsNoTracking()
            .Where(c => caseIds.Contains(c.Id) && held.Contains(c.Id))
            .OrderBy(static c => c.Year).ThenBy(static c => c.Index)
            .Select(static c => new { c.Index, c.Year })
            .FirstOrDefaultAsync(cancellationToken);
        return found is null
            ? null
            : Error.Conflict(Texts.T("Знищувати документи справи {0} заборонено: діє правова заборона на справу або на її документ.", $"{found.Index} ({found.Year})"), HeldCode);
    }

    /// <summary>
    /// Lists the holds in force on a case and on its documents, or on one document.
    /// </summary>
    /// <param name="caseFileId">The case, if any.</param>
    /// <param name="documentIds">The documents asked about by themselves.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The holds, the latest first.</returns>
    public async Task<IReadOnlyList<LegalHoldDto>> ListAsync(Guid? caseFileId, IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken)
    {
        var documents = db.Documents;
        return await db.LegalHolds.AsNoTracking()
            .Where(h => h.LiftedAt == null)
            .Where(h => (h.CaseFileId != null && h.CaseFileId == caseFileId)
                || documentIds.Contains(h.DocumentId!.Value)
                || (caseFileId != null && documents.Any(d => d.Id == h.DocumentId && d.CaseFileId == caseFileId)))
            .OrderByDescending(static h => h.PlacedAt)
            .Take(LegalHoldDto.MaxListed)
            .Select(h => new LegalHoldDto(
                h.Id,
                h.CaseFileId,
                documents.Where(d => d.Id == h.DocumentId).Select(static d => d.RegistrationNumber).FirstOrDefault(),
                h.Reason,
                h.PlacedAt,
                h.PlacedBy!.LastName + " " + h.PlacedBy.FirstName))
            .ToListAsync(cancellationToken);
    }
}
