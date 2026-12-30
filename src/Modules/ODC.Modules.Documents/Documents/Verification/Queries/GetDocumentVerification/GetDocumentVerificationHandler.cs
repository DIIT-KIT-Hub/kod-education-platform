using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Modules.Documents.Documents.Import.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Persistence;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;

/// <summary>
/// Reads the stored evidence. Neither a signature file nor a certification authority is asked: the protocol tells what
/// was established when a signature was received, not what a check would find today.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="visibility">Which version of the document the user sees.</param>
/// <param name="access">Since when the annulled signatures are the user's to read.</param>
/// <param name="codes">Reads the public codes of the annexes.</param>
/// <param name="annulment">Tells by which act the document is annulled.</param>
/// <param name="time">The clock.</param>
internal sealed class GetDocumentVerificationHandler(OrganizationDbContext db, DocumentService desk, DocumentVisibility visibility, DocumentAccess access, VerificationCodeDesk codes, AnnulmentCard annulment, TimeProvider time)
    : IRequestHandler<GetDocumentVerificationQuery, Result<DocumentVerificationDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentVerificationDto>> HandleAsync(GetDocumentVerificationQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.DocumentId;
        if (!await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var document = await db.FirstOrDefaultSplitAsync(
            db.Documents
                .AsNoTracking()
                .Include(static d => d.Signatures).ThenInclude(static s => s.User)
                .Include(static d => d.Signatures).ThenInclude(static s => s.ActedForUser)
                .Include(static d => d.AnnulledSignatures).ThenInclude(static s => s.User)
                .Include(static d => d.AnnulledSignatures).ThenInclude(static s => s.ActedForUser)
                .Include(static d => d.SentVersion),
            d => d.Id == id,
            cancellationToken);
        if (document is null)
        {
            return DocumentService.NotFound();
        }

        var sent = await visibility.FindShownVersionAsync(document, cancellationToken);
        var file = sent?.File ?? document.File;
        var formerSince = await access.FindFormerSinceAsync(document, cancellationToken);
        var imported = document.IsImported ? await ListImportedAsync(document.PackageId ?? document.Id, cancellationToken) : null;
        return new DocumentVerificationDto(
            document.RegistrationNumber,
            sent?.Title ?? document.Title,
            new DocumentFileInfoDto(file.FileName, file.ContentType, file.Size, file.Sha256, file.IsPdf),
            document.Signatures.OrderBy(static s => s.SignedAt).Select(Describe).ToList(),
            document.AnnulledSignatures.Where(s => formerSince is null || s.AnnulledAt >= formerSince).OrderByDescending(static s => s.AnnulledAt).ThenBy(static s => s.SignedAt).Select(Describe).ToList(),
            time.GetUtcNow(),
            await ListAnnexesAsync(document, imported?.Count ?? 0, cancellationToken),
            await FindMainNumberAsync(document, cancellationToken),
            sent?.SignatureInternational ?? document.SignatureInternational,
            imported,
            document.AnnulledAt,
            document.AnnulledAt is null ? null : (await annulment.DescribeAsync(document, cancellationToken))?.ActNumber);
    }

    /// <summary>
    /// Where the signing time came from. The verifier takes the time of a verified time-stamp, else the one the signature
    /// states when it is near the receipt, else the receipt; it names a level above the basic one only when it verified a
    /// time-stamp. So the level and the two moments tell the source, and where they do not, nothing is guessed.
    /// </summary>
    /// <param name="check">Who verified the signature.</param>
    /// <param name="level">The level found in it.</param>
    /// <param name="signedAt">The signing time.</param>
    /// <param name="receivedAt">The moment of receipt, or <see langword="null"/> when it is not kept.</param>
    /// <returns>The source.</returns>
    internal static SigningTimeSource SourceOf(SignatureCheck check, string? level, DateTimeOffset signedAt, DateTimeOffset? receivedAt)
    {
        if (check != SignatureCheck.Server || level is null)
        {
            return SigningTimeSource.Unknown;
        }

        if (level is not (SignatureChain.CadesBasic or SignatureChain.BaselineBasic))
        {
            return SigningTimeSource.TimeStamp;
        }

        if (receivedAt is not { } received)
        {
            return SigningTimeSource.Unknown;
        }

        return signedAt == received ? SigningTimeSource.Receipt : SigningTimeSource.SignatureAttribute;
    }

    /// <summary>
    /// Describes a signature that counts.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <returns>The description.</returns>
    private static SignatureEvidenceDto Describe(DocumentSignature signature)
        => new(
            signature.Id,
            signature.SignerId,
            signature.SignerName,
            signature.Format,
            signature.Packaging,
            signature.Level,
            SignerCertificateDto.From(signature.Certificate),
            signature.SignedAt,
            SourceOf(signature.Check, signature.Level, signature.SignedAt, signature.CreatedAt),
            signature.CreatedAt,
            signature.Check,
            signature.SignedFileSha256,
            null,
            null,
            signature.ActedForUser?.FullName,
            signature.Kind,
            signature.OrganizationCode,
            signature.OrganizationName);

    /// <summary>
    /// Describes an annulled signature: the moment it was received is not kept with it.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <returns>The description.</returns>
    private static SignatureEvidenceDto Describe(AnnulledSignature signature)
        => new(
            signature.Id,
            signature.SignerId,
            signature.SignerName,
            signature.Format,
            signature.Packaging,
            signature.Level,
            SignerCertificateDto.From(signature.Certificate),
            signature.SignedAt,
            SourceOf(signature.Check, signature.Level, signature.SignedAt, null),
            null,
            signature.Check,
            signature.SignedFile.Sha256,
            signature.Reason,
            signature.AnnulledAt,
            signature.ActedForUser?.FullName,
            signature.Kind,
            signature.OrganizationCode,
            signature.OrganizationName);

    /// <summary>
    /// Lists what the last check found in the signatures of an imported document.
    /// </summary>
    /// <param name="mainId">The main document of the package.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signatures in the order of the file.</returns>
    private async Task<IReadOnlyList<ImportedSignatureDto>> ListImportedAsync(Guid mainId, CancellationToken cancellationToken)
    {
        var imports = db.DocumentImports.AsNoTracking().Where(i => i.DocumentId == mainId).Select(static i => i.Id);
        var found = await db.ImportedSignatures.AsNoTracking().Where(s => imports.Contains(s.ImportId)).OrderBy(static s => s.Order).ToListAsync(cancellationToken);
        return found.ConvertAll(static s => ImportedSignatureDto.Of(s));
    }

    /// <summary>
    /// Lists the annexes the user sees, each as they see it, with the addresses that verify them.
    /// </summary>
    /// <param name="main">The document.</param>
    /// <param name="importedSignatures">How many signatures the import of the package has, if it is an imported one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The annexes in their order.</returns>
    private async Task<IReadOnlyList<VerificationAnnexDto>> ListAnnexesAsync(Document main, int importedSignatures, CancellationToken cancellationToken)
    {
        if (main.AnnexCount == 0)
        {
            return [];
        }

        var visible = await visibility.FindAnnexesAsync(main.Id, cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var rows = await visible
            .OrderBy(static d => d.PackageOrder)
            .Select(d => new
            {
                d.Id,
                d.RegistrationNumber,
                Title = withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title,
                FileName = withheld.Contains(d.Id) ? d.SentVersion!.File.FileName : d.File.FileName,
                ContentType = withheld.Contains(d.Id) ? d.SentVersion!.File.ContentType : d.File.ContentType,
                Size = withheld.Contains(d.Id) ? d.SentVersion!.File.Size : d.File.Size,
                Sha256 = withheld.Contains(d.Id) ? d.SentVersion!.File.Sha256 : d.File.Sha256,
                StorageKey = withheld.Contains(d.Id) ? d.SentVersion!.File.StorageKey : d.File.StorageKey,
                Signatures = d.Origin == DocumentOrigin.Imported ? importedSignatures : d.Signatures.Count,
            })
            .ToListAsync(cancellationToken);
        var ids = rows.ConvertAll(static r => r.Id);
        var inForce = await db.DocumentVerificationCodes.AsNoTracking().Where(c => ids.Contains(c.DocumentId) && c.RevokedAt == null).ToDictionaryAsync(static c => c.DocumentId, cancellationToken);
        return rows.ConvertAll(r => new VerificationAnnexDto(
            r.Id,
            r.RegistrationNumber,
            r.Title,
            new DocumentFileInfoDto(r.FileName, r.ContentType, r.Size, r.Sha256, new StoredFile(r.FileName, r.ContentType, r.Size, r.Sha256, r.StorageKey).IsPdf),
            r.Signatures,
            inForce.TryGetValue(r.Id, out var code) ? codes.FindAddress(code) : null));
    }

    /// <summary>
    /// Finds the number of the document this one is an annex of.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number, or <see langword="null"/> when it is no annex.</returns>
    private async Task<string?> FindMainNumberAsync(Document document, CancellationToken cancellationToken)
        => document.PackageId is { } mainId
            ? await db.Documents.AsNoTracking().Where(d => d.Id == mainId).Select(static d => d.RegistrationNumber).FirstOrDefaultAsync(cancellationToken)
            : null;
}
