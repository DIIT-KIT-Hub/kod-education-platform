using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.UpdateCaseFile;

/// <summary>
/// Changes the case.
/// </summary>
/// <param name="desk">The shared rules of the cases.</param>
internal sealed class UpdateCaseFileHandler(CaseFileDesk desk) : IRequestHandler<UpdateCaseFileCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateCaseFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindKeptAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var caseFile = found.Value;
        if (Revisions.IsStale(request.Revision, CaseFileDesk.RevisionOf(caseFile)))
        {
            return Error.Concurrency();
        }

        if (request.Details.OrganizationUnitId != caseFile.OrganizationUnitId
            && await desk.CheckUnitAsync(request.Details.OrganizationUnitId, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            caseFile.Update(request.Details);
            desk.Record(AuditActions.CaseFileUpdated, caseFile);
            return await desk.SaveAsync(cancellationToken);
        });
    }
}
