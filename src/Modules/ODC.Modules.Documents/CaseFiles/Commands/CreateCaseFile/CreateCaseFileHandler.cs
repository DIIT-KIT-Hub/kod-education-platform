using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.CreateCaseFile;

/// <summary>
/// Adds the case.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateCaseFileHandler(OrganizationDbContext db, CaseFileDesk desk, IAuditLogger audit) : IRequestHandler<CreateCaseFileCommand, Result<Guid>>
{
    /// <summary>
    /// The error code of a case beyond the limit of a year.
    /// </summary>
    public const string LimitCode = "casefile_limit";

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateCaseFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.CheckUnitAsync(request.Details.OrganizationUnitId, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                await desk.LockYearAsync(request.Year, ct);
                if (await db.CaseFiles.CountAsync(c => c.Year == request.Year, ct) >= CaseFile.MaxPerYear)
                {
                    return Error.Validation(Texts.T("У номенклатурі одного року може бути щонайбільше {0} справ.", CaseFile.MaxPerYear), LimitCode);
                }

                var caseFile = new CaseFile(request.Year, request.Details);
                db.CaseFiles.Add(caseFile);
                desk.Record(AuditActions.CaseFileCreated, caseFile);
                var saved = await desk.SaveAsync(ct);
                return saved.IsSuccess ? caseFile.Id : saved.Error;
            },
            async (created, ct) => created.IsSuccess && await db.CaseFiles.AnyAsync(c => c.Id == created.Value, ct),
            cancellationToken));
    }
}
