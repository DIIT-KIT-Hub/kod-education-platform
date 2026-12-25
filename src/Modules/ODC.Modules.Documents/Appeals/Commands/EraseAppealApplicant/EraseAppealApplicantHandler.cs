using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;

/// <summary>
/// Erases the personal data of an applicant, as the retention would later.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class EraseAppealApplicantHandler(AppealDesk desk) : IRequestHandler<EraseAppealApplicantCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(EraseAppealApplicantCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealApplicantErased,
            static change =>
            {
                change.Appeal.Erase(change.UserId, change.Moment);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
