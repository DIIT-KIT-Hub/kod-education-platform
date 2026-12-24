using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Commands.RevokeVerificationCode;

/// <summary>
/// Revokes the code in force.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="documents">The shared document rules (who manages a document).</param>
/// <param name="desk">The rules of the codes.</param>
/// <param name="time">The clock.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RevokeVerificationCodeHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService documents, VerificationCodeDesk desk, TimeProvider time, IAuditLogger audit)
    : IRequestHandler<RevokeVerificationCodeCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RevokeVerificationCodeCommand request, CancellationToken cancellationToken)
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

        if (!await documents.MayManageAsync(document, cancellationToken))
        {
            return Error.Forbidden(Texts.T("Відкликати код перевірки можуть лише автор документа та ті, хто керує документами."));
        }

        if (await desk.FindInForceAsync(document.Id, cancellationToken) is not { } code)
        {
            return Error.NotFound(Texts.T("Документ не має коду перевірки."));
        }

        code.Revoke(me, time.GetUtcNow());
        audit.Add(AuditActions.DocumentVerificationCodeRevoked, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
