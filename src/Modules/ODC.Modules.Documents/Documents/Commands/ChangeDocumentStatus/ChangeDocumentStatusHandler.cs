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
/// <param name="submissions">How often documents may be sent.</param>
/// <param name="files">Deletes the file the signers were sent before, once nothing refers to it.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ChangeDocumentStatusHandler(DocumentService desk, SubmissionLimits submissions, DocumentFiles files, ICurrentUser currentUser, TimeProvider timeProvider)
    : IRequestHandler<ChangeDocumentStatusCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ChangeDocumentStatusCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Status switch
        {
            DocumentStatus.InSigning => await SubmitAsync(request.Id, cancellationToken),
            DocumentStatus.Draft => await WithdrawAsync(request.Id, cancellationToken),
            DocumentStatus.Archived => await desk.UpdateAsManagerAsync(request.Id, static document => document.Archive(), AuditActions.DocumentArchived, cancellationToken),
            _ => Result.Failure(Error.Validation(Texts.T("Документ не можна перевести в цей статус."))),
        };
    }

    /// <summary>
    /// Sends a document along its route and tells the participants whose stage opened.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<Result> SubmitAsync(Guid id, CancellationToken cancellationToken)
    {
        Document? sent = null;
        string? previousFile = null;
        var result = await desk.UpdateAsAuthorAsync(
            id,
            document =>
            {
                previousFile = document.SentVersion?.File.StorageKey;
                document.Submit(timeProvider.GetUtcNow());
                sent = document;
            },
            AuditActions.DocumentSubmitted,
            document => Task.FromResult(CheckLimits(document)),
            cancellationToken);
        if (result.IsSuccess && sent is not null && previousFile is not null)
        {
            await files.DeleteUnusedAsync(sent, [previousFile]);
        }

        return result;
    }

    /// <summary>
    /// Counts the sending of a document that can be sent (the domain refuses another one, which reaches nobody).
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The refusal when too much was sent, else <see langword="null"/>.</returns>
    private Error? CheckLimits(Document document)
    {
        if (currentUser.Id is not { } me || !document.IsEditable || !document.Signers.Any(static s => RouteRules.IsBlocking(s.Role)))
        {
            return null;
        }

        return submissions.Count(me, document.Id, document.Signers.Select(static s => s.UserId)).Error;
    }

    /// <summary>
    /// Takes a document back from signing, unless a signer is signing it at this moment.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private Task<Result> WithdrawAsync(Guid id, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return desk.UpdateAsAuthorAsync(
            id,
            document => document.Withdraw(document.AuthorId, now),
            AuditActions.DocumentWithdrawn,
            document => desk.CheckNobodySignsAsync(document, document.AuthorId, now, cancellationToken),
            cancellationToken);
    }
}
