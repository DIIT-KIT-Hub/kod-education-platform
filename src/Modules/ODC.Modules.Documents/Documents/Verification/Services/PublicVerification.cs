using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Persistence;
using ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Documents.Verification.Services;

/// <summary>
/// Reads what anybody holding a copy with the code may learn of a document (scoped, in a scope of the document's
/// organization). It is all the public page ever gets: never the title, the description, the name of the file, the
/// comments, whoever has not signed yet, who put the seal of the organization, nor a person's position, address, photo or taxpayer number.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="organization">The organization.</param>
/// <param name="codes">Addresses the codes of the annexes.</param>
internal sealed class PublicVerification(OrganizationDbContext db, OrganizationContext organization, VerificationCodes codes)
{
    /// <summary>
    /// Finds a document by the hash of its code in force.
    /// </summary>
    /// <param name="codeHash">The hash.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What is told of the document, or <see langword="null"/>.</returns>
    public async Task<VerifiedDocumentDto?> FindAsync(string codeHash, CancellationToken cancellationToken)
    {
        var id = await db.DocumentVerificationCodes
            .AsNoTracking()
            .Where(c => c.CodeHash == codeHash && c.RevokedAt == null)
            .Select(static c => (Guid?)c.DocumentId)
            .FirstOrDefaultAsync(cancellationToken);
        if (id is not { } documentId)
        {
            return null;
        }

        var document = await db.FirstOrDefaultSplitAsync(
            db.Documents
                .AsNoTracking()
                .Include(static d => d.Signers)
                .Include(static d => d.Signatures).ThenInclude(static s => s.User)
                .Include(static d => d.AnnulledSignatures)
                .Include(static d => d.DocumentType)
                .Include(static d => d.SentVersion).ThenInclude(static v => v!.DocumentType),
            d => d.Id == documentId,
            cancellationToken);
        if (document is null)
        {
            return null;
        }

        var imported = document.IsImported ? await ListImportedAsync(document.PackageId ?? document.Id, cancellationToken) : [];
        var annexes = document.AnnexCount == 0 ? [] : await ListAnnexesAsync(document.Id, imported.Count, cancellationToken);
        var mainNumber = document.PackageId is { } mainId
            ? await db.Documents.AsNoTracking().Where(d => d.Id == mainId).Select(static d => d.RegistrationNumber).FirstOrDefaultAsync(cancellationToken)
            : null;
        return Describe(document, organization.Require().Name, annexes, mainNumber, imported);
    }

    /// <summary>
    /// Tells what state the document is in, in the words of the public page.
    /// </summary>
    /// <param name="document">The document with its signatures and annulled signatures.</param>
    /// <returns>The state.</returns>
    internal static VerifiedDocumentState StateOf(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Status switch
        {
            DocumentStatus.Signed => VerifiedDocumentState.Signed,
            DocumentStatus.Approved => VerifiedDocumentState.Approved,
            DocumentStatus.InSigning when document.AnnulledSignatures.Count > 0 => VerifiedDocumentState.SentAgain,
            DocumentStatus.InSigning => VerifiedDocumentState.InSigning,
            DocumentStatus.Annulled => VerifiedDocumentState.Annulled,
            DocumentStatus.Archived when document.ArchivedFrom == DocumentStatus.Annulled => VerifiedDocumentState.Annulled,
            DocumentStatus.Archived when document.ArchivedFrom is DocumentStatus.Signed or DocumentStatus.Approved => VerifiedDocumentState.Archived,
            DocumentStatus.Archived => VerifiedDocumentState.ArchivedUnfinished,
            _ => VerifiedDocumentState.NotInForce,
        };
    }

    /// <summary>
    /// Describes a document. While its author corrects it, it is the one last sent: nobody outside learns of a draft.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="organizationName">The organization's name.</param>
    /// <param name="annexes">Its annexes.</param>
    /// <param name="mainNumber">The number of the document it is an annex of, if it is one.</param>
    /// <param name="imported">The signatures of an imported document.</param>
    /// <returns>The description.</returns>
    private static VerifiedDocumentDto Describe(Document document, string organizationName, IReadOnlyList<VerifiedAnnexDto> annexes, string? mainNumber, IReadOnlyList<PublicImportedSignatureDto> imported)
    {
        var file = document.SentVersion?.File ?? document.File;
        var type = document.SentVersion is { } sent ? sent.DocumentType : document.DocumentType;
        var signatures = document.Signatures
            .OrderBy(static s => s.SignedAt)
            .Select(static signature => new PublicSignatureDto(
                signature.Kind == SignatureKind.Seal ? $"{signature.OrganizationName} (ЄДРПОУ {signature.OrganizationCode})" : signature.SignerName,
                RouteRules.RoleOf(signature.Kind),
                signature.SignedAt,
                signature.Certificate.IssuerName,
                signature.Certificate.SerialNumber,
                signature.Level,
                signature.Check == SignatureCheck.Server))
            .ToList();
        return new VerifiedDocumentDto(
            organizationName,
            document.RegistrationNumber,
            document.RegisteredOn is { } day ? KyivTime.StartOfDay(day) : document.CreatedAt,
            type is { IsBuiltIn: true } ? DocumentTypeNames.Display(type.Name, isBuiltIn: true) : null,
            StateOf(document),
            file.Sha256,
            file.Size,
            signatures,
            document.AnnulledSignatures.Count,
            annexes,
            mainNumber,
            document.IsImported,
            imported,
            document.AnnulledAt);
    }

    /// <summary>
    /// Lists what the last check found in the signatures of an imported document.
    /// </summary>
    /// <param name="mainId">The main document of the package.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signatures in the order of the file.</returns>
    private async Task<IReadOnlyList<PublicImportedSignatureDto>> ListImportedAsync(Guid mainId, CancellationToken cancellationToken)
    {
        var imports = db.DocumentImports.AsNoTracking().Where(i => i.DocumentId == mainId).Select(static i => i.Id);
        var found = await db.ImportedSignatures.AsNoTracking().Where(s => imports.Contains(s.ImportId)).OrderBy(static s => s.Order).ToListAsync(cancellationToken);
        return found.ConvertAll(static s => new PublicImportedSignatureDto(
            s.Certificate.SubjectFullName,
            s.SignedAt,
            s.TimeSource,
            s.Certificate.IssuerName,
            s.Certificate.SerialNumber,
            s.Level,
            s.Verdict,
            s.Reason));
    }

    /// <summary>
    /// Lists the annexes that were sent with a document, by the files they were sent with while the author corrects them.
    /// </summary>
    /// <param name="mainId">The document.</param>
    /// <param name="importedSignatures">How many signatures the import of the package has, if it is an imported one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The annexes in their order.</returns>
    private async Task<IReadOnlyList<VerifiedAnnexDto>> ListAnnexesAsync(Guid mainId, int importedSignatures, CancellationToken cancellationToken)
    {
        var inForce = db.DocumentVerificationCodes;
        var rows = await db.Documents
            .AsNoTracking()
            .Where(d => d.PackageId == mainId && (d.SubmittedAt != null || d.Origin == DocumentOrigin.Imported))
            .OrderBy(static d => d.PackageOrder)
            .Select(d => new
            {
                d.RegistrationNumber,
                Sha256 = d.SentVersion != null ? d.SentVersion.File.Sha256 : d.File.Sha256,
                Size = d.SentVersion != null ? d.SentVersion.File.Size : d.File.Size,
                Signatures = d.Origin == DocumentOrigin.Imported ? importedSignatures : d.Signatures.Count,
                Code = inForce.Where(c => c.DocumentId == d.Id && c.RevokedAt == null).Select(static c => c.EncryptedCode).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var organizationCode = organization.Require().Code;
        return rows.ConvertAll(r => new VerifiedAnnexDto(
            r.RegistrationNumber,
            r.Sha256,
            r.Size,
            r.Signatures,
            r.Code is { } encrypted && codes.Unprotect(encrypted) is { } code ? codes.AddressOf(organizationCode, code) : null));
    }
}
