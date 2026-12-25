using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Services;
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
/// <param name="externalInvitations">Whether people without an account may be invited.</param>
/// <param name="files">Deletes the file the signers were sent before, once nothing refers to it.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ChangeDocumentStatusHandler(
    DocumentService desk,
    SubmissionLimits submissions,
    ExternalInvitations externalInvitations,
    DocumentFiles files,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IRequestHandler<ChangeDocumentStatusCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ChangeDocumentStatusCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Status switch
        {
            DocumentStatus.InSigning => await SubmitAsync(request.Id, cancellationToken),
            DocumentStatus.Draft => await WithdrawAsync(request.Id, cancellationToken),
            DocumentStatus.Archived => await desk.UpdateAsManagerAsync(request.Id, static package => package.Archive(), AuditActions.DocumentArchived, cancellationToken),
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
        List<(Document Document, string PreviousFile)> sent = [];
        var result = await desk.UpdateAsAuthorAsync(
            id,
            package =>
            {
                sent = [.. package.Documents.Where(static d => d.SentVersion is not null).Select(static d => (d, d.SentVersion!.File.StorageKey))];
                package.Submit(timeProvider.GetUtcNow());
            },
            AuditActions.DocumentSubmitted,
            package => CheckLimitsAsync(package.Main, cancellationToken),
            cancellationToken);
        if (result.IsSuccess)
        {
            foreach (var (document, previousFile) in sent)
            {
                await files.DeleteUnusedAsync(document, [previousFile]);
            }
        }

        return result;
    }

    /// <summary>
    /// Counts the sending of a document that can be sent (the domain refuses another one, which reaches nobody). A document
    /// with annexes is one sending: its participants are told of it once, and the space of every file was counted as it was added.
    /// </summary>
    /// <param name="document">The main document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal when too much was sent, else <see langword="null"/>.</returns>
    private async Task<Error?> CheckLimitsAsync(Document document, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || !document.IsEditable || !document.AsksSomebody)
        {
            return null;
        }

        if (await externalInvitations.CheckSendingAsync(document.InvitedSigners.Count(static s => s.Status != SignerStatus.Signed), cancellationToken) is { } uninvited)
        {
            return uninvited;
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
            package => package.Withdraw(package.Main.AuthorId, now),
            AuditActions.DocumentWithdrawn,
            package => desk.CheckNobodySignsAsync(package, package.Main.AuthorId, now, cancellationToken),
            cancellationToken);
    }
}
