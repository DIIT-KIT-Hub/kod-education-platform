using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.CloseAppeal;

/// <summary>
/// Closes an appeal.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="db">The organization's database.</param>
internal sealed class CloseAppealHandler(AppealDesk desk, OrganizationDbContext db) : IRequestHandler<CloseAppealCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(CloseAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealClosed,
            async change =>
            {
                // An answer annulled since answers nothing: the report would count the appeal as done in time (review R9-F03).
                if (change.Appeal.AnswerDocumentId is { } answer && await db.Documents.AnyAsync(d => d.Id == answer && d.AnnulledAt != null, cancellationToken))
                {
                    return Error.Conflict(Texts.T("Документ-відповідь анульовано, тому закрити звернення ним не можна. Поверніть звернення до роботи й дайте іншу відповідь."));
                }

                change.Appeal.Close(request.Outcome, request.AnsweredOn, request.Note, change.UserId, change.Moment, request.AnsweredTime);
                return null;
            },
            cancellationToken);
    }
}
