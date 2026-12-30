using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;

/// <summary>
/// Erases the personal data of an applicant, as the retention would later; the files prepared before go with them, since
/// one may still name the applicant.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="db">The organization's database.</param>
internal sealed class EraseAppealApplicantHandler(AppealDesk desk, OrganizationDbContext db) : IRequestHandler<EraseAppealApplicantCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(EraseAppealApplicantCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var erased = await desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealApplicantErased,
            static change =>
            {
                change.Appeal.Erase(change.UserId, change.Moment);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
        if (erased.IsSuccess)
        {
            // The applicant is erased already: this is not given up with the request.
            await PreparedFiles.ExpireAllAsync(db, CancellationToken.None);
        }

        return erased;
    }
}
