using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.LinkAppealAnswer;

/// <summary>
/// Names the answer. The appeal opens the document to nobody: it is seen by whoever sees it anyway.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="access">Which documents the user reads.</param>
internal sealed class LinkAppealAnswerHandler(AppealDesk desk, DocumentAccess access) : IRequestHandler<LinkAppealAnswerCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(LinkAppealAnswerCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.CarryOutAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealAnswerLinked,
            async change =>
            {
                if (await access.FindAsync(request.DocumentId, cancellationToken) is not { } reading)
                {
                    return Error.NotFound(Texts.T("Документ не знайдено."));
                }

                if (reading.Document.Flow == DocumentFlow.Incoming)
                {
                    return Error.Validation(Texts.T("Відповіддю може бути лише документ організації, а не вхідний."));
                }

                change.Appeal.LinkAnswer(reading.Document.Id, reading.Document.CompletedAt, change.UserId, change.Moment);
                return null;
            },
            cancellationToken);
    }
}
