using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Domain;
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

                var document = reading.Document;
                if (Check(document) is { } refusal)
                {
                    return refusal;
                }

                // A refused document may still be corrected and signed: until then it answers nothing (review R9-E01).
                change.Appeal.LinkAnswer(document.Id, document.IsCompleted ? document.CompletedAt : null, change.UserId, change.Moment);
                return null;
            },
            cancellationToken);
    }

    /// <summary>
    /// Refuses a document that can never answer an appeal.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? Check(Document document)
    {
        if (document.Flow == DocumentFlow.Incoming)
        {
            return Error.Validation(Texts.T("Відповіддю може бути лише документ організації, а не вхідний."));
        }

        if (document.AnnulledAt is not null)
        {
            return Error.Validation(Texts.T("Цей документ анульовано, тому відповіддю він бути не може. Оберіть інший."));
        }

        // It never goes along a route here, so the appeal would wait for its signature for ever (review R9-E08).
        return document.IsImported
            ? Error.Validation(Texts.T("Цей документ підписали не в кабінеті, тому обрати його відповіддю не можна. Закрийте звернення без документа: вкажіть день відповіді та як її надали."))
            : null;
    }
}
