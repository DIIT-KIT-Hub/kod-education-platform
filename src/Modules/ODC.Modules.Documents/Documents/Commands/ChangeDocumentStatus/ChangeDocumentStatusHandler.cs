using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;

/// <summary>
/// Applies the transition.
/// </summary>
/// <param name="desk">The shared document rules.</param>
/// <param name="submissions">How often a document may be sent again.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ChangeDocumentStatusHandler(DocumentService desk, SubmissionLimits submissions, ICurrentUser currentUser, TimeProvider timeProvider)
    : IRequestHandler<ChangeDocumentStatusCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ChangeDocumentStatusCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Status switch
        {
            DocumentStatus.InSigning => await SubmitAsync(request.Id, cancellationToken),
            DocumentStatus.Draft => await desk.UpdateAsAuthorAsync(request.Id, static document => document.Withdraw(), AuditActions.DocumentWithdrawn, cancellationToken),
            DocumentStatus.Archived => await desk.UpdateAsManagerAsync(request.Id, static document => document.Archive(), AuditActions.DocumentArchived, cancellationToken),
            _ => Result.Failure(Error.Validation(Texts.T("Документ не можна перевести в цей статус."))),
        };
    }

    /// <summary>
    /// Sends a document for signing and tells the signers whose turn came.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<Result> SubmitAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.Id is { } me && submissions.Count(me, id) is { IsSuccess: false } tooOften)
        {
            return tooOften;
        }

        return await desk.UpdateAsAuthorAsync(id, document => document.Submit(timeProvider.GetUtcNow()), AuditActions.DocumentSubmitted, cancellationToken);
    }
}
