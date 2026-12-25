using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Domain;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Persistence;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;

/// <summary>
/// Creates the code once: whoever asks later, or at the same moment, gets the same one. The signed annexes of the document get
/// codes of their own with it, since its sheet and its public page lead to them.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The rules of the codes.</param>
/// <param name="codes">Encrypts the code.</param>
/// <param name="time">The clock.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateVerificationCodeHandler(OrganizationDbContext db, ICurrentUser currentUser, VerificationCodeDesk desk, VerificationCodes codes, TimeProvider time, IAuditLogger audit)
    : IRequestHandler<CreateVerificationCodeCommand, Result<DocumentVerificationCodeDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentVerificationCodeDto>> HandleAsync(CreateVerificationCodeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (await desk.FindDocumentAsync(request.DocumentId, cancellationToken) is not { } document)
        {
            return DocumentService.NotFound();
        }

        var existing = await desk.FindInForceAsync(document.Id, cancellationToken);
        var annexes = desk.MayCreate(document) ? await desk.FindAnnexesWithoutCodeAsync(document, cancellationToken) : [];
        if (existing is not null && annexes.Count == 0)
        {
            return await desk.DescribeAsync(document, existing, cancellationToken);
        }

        if (!VerificationCodeDesk.IsSigned(document))
        {
            return Error.Conflict(Texts.T("Код перевірки можна створити лише для документа, який хтось уже підписав."), "verification_unsigned");
        }

        if (!desk.MayCreate(document))
        {
            return Error.Forbidden(Texts.T("Код перевірки створюють працівники організації, якій належить документ."));
        }

        var code = existing ?? Add(document.Id, me, document.NumberInTrail);
        foreach (var (annexId, number) in annexes)
        {
            _ = Add(annexId, me, $"{number ?? Document.NoNumber} → {document.NumberInTrail}");
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
        {
            // Somebody else opened the sheet at the same moment: their code is the document's.
            db.DiscardChanges();
            audit.Discard();
            code = await desk.FindInForceAsync(document.Id, cancellationToken);
            if (code is null)
            {
                return Error.Concurrency();
            }
        }

        return await desk.DescribeAsync(document, code, cancellationToken);
    }

    /// <summary>
    /// Adds a new code of a document.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="createdBy">Who creates it.</param>
    /// <param name="details">The details of the audit entry.</param>
    /// <returns>The code, not saved yet.</returns>
    private DocumentVerificationCode Add(Guid documentId, Guid createdBy, string details)
    {
        var text = VerificationCodes.Create();
        var code = new DocumentVerificationCode(documentId, VerificationCodes.HashOf(text), codes.Protect(text), createdBy, time.GetUtcNow());
        db.DocumentVerificationCodes.Add(code);
        audit.Add(AuditActions.DocumentVerificationCodeCreated, nameof(Document), documentId.ToString(), details);
        return code;
    }
}
