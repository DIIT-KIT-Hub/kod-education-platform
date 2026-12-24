using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Persistence;
using ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;

namespace ODC.Modules.Documents.Documents.Verification.Services;

/// <summary>
/// Reads what anybody holding a copy with the code may learn of a document (scoped, in a scope of the document's
/// organization). It is all the public page ever gets: never the title, the description, the name of the file, the
/// comments, whoever has not signed yet, nor a person's position, address, photo or taxpayer number.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="organization">The organization.</param>
internal sealed class PublicVerification(OrganizationDbContext db, OrganizationContext organization)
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
        return document is null ? null : Describe(document, organization.Require().Name);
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
    /// <returns>The description.</returns>
    private static VerifiedDocumentDto Describe(Document document, string organizationName)
    {
        var file = document.SentVersion?.File ?? document.File;
        var type = document.SentVersion is { } sent ? sent.DocumentType : document.DocumentType;
        var signatures = document.Signatures
            .OrderBy(static s => s.SignedAt)
            .Select(signature => new PublicSignatureDto(
                signature.User!.FullName,
                document.Signers.FirstOrDefault(s => s.UserId == signature.UserId)?.Role ?? ParticipantRole.Sign,
                signature.SignedAt,
                signature.Certificate.IssuerName,
                signature.Certificate.SerialNumber,
                signature.Level,
                signature.Check == SignatureCheck.Server))
            .ToList();
        return new VerifiedDocumentDto(
            organizationName,
            document.RegistrationNumber,
            document.CreatedAt,
            type is { IsBuiltIn: true } ? DocumentTypeNames.Display(type.Name, isBuiltIn: true) : null,
            StateOf(document),
            file.Sha256,
            file.Size,
            signatures,
            document.AnnulledSignatures.Count);
    }
}
