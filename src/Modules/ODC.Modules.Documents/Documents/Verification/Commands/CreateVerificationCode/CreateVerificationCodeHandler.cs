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
/// Creates the code once: whoever asks later, or at the same moment, gets the same one.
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

        if (await desk.FindInForceAsync(document.Id, cancellationToken) is { } existing)
        {
            return await desk.DescribeAsync(document, existing, cancellationToken);
        }

        if (document.Signatures.Count == 0)
        {
            return Error.Conflict(Texts.T("Код перевірки можна створити лише для документа, який хтось уже підписав."), "verification_unsigned");
        }

        if (!desk.MayCreate(document))
        {
            return Error.Forbidden(Texts.T("Код перевірки створюють працівники організації, якій належить документ."));
        }

        var text = VerificationCodes.Create();
        var code = new DocumentVerificationCode(document.Id, VerificationCodes.HashOf(text), codes.Protect(text), me, time.GetUtcNow());
        db.DocumentVerificationCodes.Add(code);
        audit.Add(AuditActions.DocumentVerificationCodeCreated, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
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
}
