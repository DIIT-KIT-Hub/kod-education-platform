using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Dtos;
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
/// <param name="time">The clock.</param>
internal sealed class GetDocumentVerificationHandler(OrganizationDbContext db, DocumentService desk, DocumentVisibility visibility, TimeProvider time)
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
        return new DocumentVerificationDto(
            document.RegistrationNumber,
            sent?.Title ?? document.Title,
            new DocumentFileInfoDto(file.FileName, file.ContentType, file.Size, file.Sha256, file.IsPdf),
            document.Signatures.OrderBy(static s => s.SignedAt).Select(Describe).ToList(),
            document.AnnulledSignatures.OrderByDescending(static s => s.AnnulledAt).ThenBy(static s => s.SignedAt).Select(Describe).ToList(),
            time.GetUtcNow());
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
            signature.UserId,
            signature.User!.FullName,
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
            signature.ActedForUser?.FullName);

    /// <summary>
    /// Describes an annulled signature: the moment it was received is not kept with it.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <returns>The description.</returns>
    private static SignatureEvidenceDto Describe(AnnulledSignature signature)
        => new(
            signature.Id,
            signature.UserId,
            signature.User!.FullName,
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
            signature.ActedForUser?.FullName);
}
