using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Domain;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;

namespace ODC.Modules.Documents.Documents.Verification.Services;

/// <summary>
/// The rules of the public codes the slices share (scoped). Whoever works in the organization and sees a signed document
/// creates its code, whoever sees the document reads the code, its author and those who manage documents revoke it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="codes">Encrypts and addresses the codes.</param>
internal sealed class VerificationCodeDesk(OrganizationDbContext db, DocumentService desk, DocumentVisibility visibility, OrganizationContext organization, VerificationCodes codes)
{
    /// <summary>
    /// Whether a document has signatures to verify: made in the cabinet, or brought in with it.
    /// </summary>
    /// <param name="document">The document with its signatures.</param>
    /// <returns>Whether it has.</returns>
    public static bool IsSigned(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Signatures.Count > 0 || document.IsImported;
    }

    /// <summary>
    /// Finds a document the current user sees.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document with its signatures, or <see langword="null"/>.</returns>
    public async Task<Document?> FindDocumentAsync(Guid id, CancellationToken cancellationToken)
        => await desk.IsVisibleAsync(id, cancellationToken)
            ? await db.Documents.AsNoTracking().IgnoreAutoIncludes().Include(static d => d.Signatures).FirstOrDefaultAsync(d => d.Id == id, cancellationToken)
            : null;

    /// <summary>
    /// Finds the code in force of a document (tracked: a revocation changes it).
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The code, or <see langword="null"/>.</returns>
    public Task<DocumentVerificationCode?> FindInForceAsync(Guid documentId, CancellationToken cancellationToken)
        => db.DocumentVerificationCodes.FirstOrDefaultAsync(c => c.DocumentId == documentId && c.RevokedAt == null, cancellationToken);

    /// <summary>
    /// Finds the codes in force of the annexes of a document (tracked).
    /// </summary>
    /// <param name="main">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Every such annex with its number and code.</returns>
    public async Task<IReadOnlyList<(Guid AnnexId, string? RegistrationNumber, DocumentVerificationCode Code)>> FindOfAnnexesAsync(Document main, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(main);
        if (main.AnnexCount == 0)
        {
            return [];
        }

        var numbers = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Where(d => d.PackageId == main.Id).ToDictionaryAsync(static d => d.Id, static d => d.RegistrationNumber, cancellationToken);
        var ids = numbers.Keys.ToList();
        var found = await db.DocumentVerificationCodes.Where(c => ids.Contains(c.DocumentId) && c.RevokedAt == null).ToListAsync(cancellationToken);
        return found.ConvertAll(c => (c.DocumentId, numbers[c.DocumentId], c));
    }

    /// <summary>
    /// Finds the signed annexes of a document that have no code in force yet.
    /// </summary>
    /// <param name="main">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their identifiers and numbers.</returns>
    public async Task<IReadOnlyList<(Guid AnnexId, string? RegistrationNumber)>> FindAnnexesWithoutCodeAsync(Document main, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(main);
        if (main.AnnexCount == 0)
        {
            return [];
        }

        var inForce = db.DocumentVerificationCodes;
        var rows = await db.Documents
            .AsNoTracking()
            .Where(d => d.PackageId == main.Id && (d.Signatures.Any() || d.Origin == DocumentOrigin.Imported) && !inForce.Any(c => c.DocumentId == d.Id && c.RevokedAt == null))
            .OrderBy(static d => d.PackageOrder)
            .Select(static d => new { d.Id, d.RegistrationNumber })
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(static r => (r.Id, r.RegistrationNumber));
    }

    /// <summary>
    /// Whether the current user may create the code of a document they see: a guest only reads the one there is, and a
    /// document nobody signed has nothing to verify.
    /// </summary>
    /// <param name="document">The document with its signatures.</param>
    /// <returns>The result.</returns>
    public bool MayCreate(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return !visibility.IsGuest && IsSigned(document);
    }

    /// <summary>
    /// Describes the code of a document to the current user.
    /// </summary>
    /// <param name="document">The document with its signatures.</param>
    /// <param name="code">Its code in force, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The code and what the user may do with it.</returns>
    public async Task<DocumentVerificationCodeDto> DescribeAsync(Document document, DocumentVerificationCode? code, CancellationToken cancellationToken)
    {
        if (code is null)
        {
            return new DocumentVerificationCodeDto(null, null, null, false, MayCreate(document), false);
        }

        var mayRevoke = await desk.MayManageAsync(document, cancellationToken);
        return codes.Unprotect(code.EncryptedCode) is { } text
            ? new DocumentVerificationCodeDto(VerificationAddress.Group(text), AddressOf(text), code.CreatedAt, false, false, mayRevoke)
            : new DocumentVerificationCodeDto(null, null, code.CreatedAt, true, false, mayRevoke);
    }

    /// <summary>
    /// The public address of a code in force.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The address, or <see langword="null"/> when the code can no longer be read.</returns>
    public string? FindAddress(DocumentVerificationCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return codes.Unprotect(code.EncryptedCode) is { } text ? AddressOf(text) : null;
    }

    /// <summary>
    /// The public address of a code in this organization.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The address.</returns>
    private string AddressOf(string code) => codes.AddressOf(organization.Require().Code, code);
}
