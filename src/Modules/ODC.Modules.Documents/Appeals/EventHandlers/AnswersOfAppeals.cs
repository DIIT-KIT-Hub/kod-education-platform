using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Appeals.EventHandlers;

/// <summary>
/// Marks an appeal as answered once the document that answers it has passed its route.
/// </summary>
/// <param name="answers">Settles the appeals.</param>
internal sealed class AnswersOfAppeals(AppealAnswers answers) : IDomainEventHandler<DocumentSigningProgressed>
{
    /// <inheritdoc />
    public Task HandleAsync(DocumentSigningProgressed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return answers.SettleAsync(domainEvent.DocumentId, cancellationToken);
    }
}
