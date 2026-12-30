using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;

/// <summary>
/// Erases the personal data of an applicant, as the retention would later; the files prepared before go with them, since
/// one may still name the applicant. A legal hold on a document of the appeal forbids it.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="holds">The legal holds in force.</param>
/// <param name="db">The organization's database.</param>
internal sealed class EraseAppealApplicantHandler(AppealDesk desk, LegalHolds holds, OrganizationDbContext db) : IRequestHandler<EraseAppealApplicantCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(EraseAppealApplicantCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var erased = await desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealApplicantErased,
            async change =>
            {
                if (await AppealRetention.HeldAppeals(db, holds).AnyAsync(a => a == request.Id, cancellationToken))
                {
                    return Error.Conflict(Texts.T("Стерти дані заявника не можна: на документ цього звернення або на його справу діє правова заборона знищення."), LegalHolds.HeldCode);
                }

                change.Appeal.Erase(change.UserId, change.Moment);
                return null;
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
