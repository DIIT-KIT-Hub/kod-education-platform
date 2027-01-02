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
/// <param name="conditions">The conditions of the stages.</param>
/// <param name="addressing">Tells which positions and groups still exist.</param>
/// <param name="submissions">How often documents may be sent.</param>
/// <param name="externalInvitations">Whether people without an account may be invited.</param>
/// <param name="files">Deletes the file the signers were sent before, once nothing refers to it.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ChangeDocumentStatusHandler(
    DocumentService desk,
    RouteConditions conditions,
    RouteAddressing addressing,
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
            DocumentStatus.InSigning => await SubmitAsync(request, cancellationToken),
            DocumentStatus.Draft => await WithdrawAsync(request.Id, cancellationToken),
            DocumentStatus.Archived => await desk.UpdateAsManagerAsync(request.Id, static package => package.Archive(), AuditActions.DocumentArchived, cancellationToken),
            _ => Result.Failure(Error.Validation(Texts.T("Документ не можна перевести в цей статус."))),
        };
    }

    /// <summary>
    /// Sends a document along its route and tells the participants whose stage opened. What goes to them is what the author was
    /// shown: a document or an annex changed since, in another window or by a program, is not sent.
    /// </summary>
    /// <param name="request">The document with the revisions the author was shown.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<Result> SubmitAsync(ChangeDocumentStatusCommand request, CancellationToken cancellationToken)
    {
        if (request.Revision is not { } revision)
        {
            return Error.Validation(Texts.T("Вкажіть версію документа, який надсилаєте."));
        }

        List<(Document Document, string PreviousFile)> sent = [];
        RouteDecision? decision = null;
        var result = await desk.UpdateAsAuthorAsync(
            request.Id,
            package =>
            {
                sent = [.. package.Documents.Where(static d => d.SentVersion is not null).Select(static d => (d, d.SentVersion!.File.StorageKey))];
                var now = timeProvider.GetUtcNow();
                if (decision is not null)
                {
                    package.Decide(decision, now);
                }

                package.Submit(now);
            },
            AuditActions.DocumentSubmitted,
            async package =>
            {
                if (!package.IsAt(revision, request.AnnexRevisions ?? []))
                {
                    return Error.Concurrency();
                }

                var decided = await conditions.DecideAsync(package.Main, cancellationToken);
                if (!decided.IsSuccess)
                {
                    return decided.Error;
                }

                decision = decided.Value;
                return await CheckRouteAsync(package, decision, cancellationToken) ?? await CheckLimitsAsync(package.Main, decision, cancellationToken);
            },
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
    /// Checks everybody the document would wait for or tell, as its creation and its change do: a draft may have waited while
    /// somebody it names left or lost the permission, and a condition may put back people the last sending left out. Whoever
    /// signed every document of the package already is asked nothing more.
    /// </summary>
    /// <param name="package">The document with its annexes.</param>
    /// <param name="decision">Which stages the document goes along, or <see langword="null"/> without conditional ones.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> CheckRouteAsync(DocumentPackage package, RouteDecision? decision, CancellationToken cancellationToken)
    {
        var document = package.Main;
        if (!document.IsEditable)
        {
            return null;
        }

        var route = (decision?.Participants ?? document.WholeRoute().SelectMany(static s => s.Participants)).ToList();
        var addressed = await addressing.DescribeAsync([new RouteStage([.. route.Where(static p => p.Address is not null)])], cancellationToken);
        if (!addressed.IsSuccess)
        {
            // The position or the group is gone since the draft was saved: the stage would wait for nobody (review R9-F04).
            return addressed.Error;
        }

        var asked = route.Where(p => p.IsPerson && !package.Documents.All(d => d.IsSignedBy(p))).ToList();
        return asked.Count == 0 ? null : await desk.CheckParticipantsAsync(asked, document.OrganizationUnitId, cancellationToken);
    }

    /// <summary>
    /// Counts the sending of a document that can be sent (the domain refuses another one, which reaches nobody). A document
    /// with annexes is one sending: its participants are told of it once, and the space of every file was counted as it was added.
    /// </summary>
    /// <param name="document">The main document.</param>
    /// <param name="decision">Which stages the document goes along, or <see langword="null"/> without conditional ones.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal when too much was sent, else <see langword="null"/>.</returns>
    private async Task<Error?> CheckLimitsAsync(Document document, RouteDecision? decision, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || !document.IsEditable || !document.AsksSomebody)
        {
            return null;
        }

        if (externalInvitations.CheckEuropean(document.InvitedSigners.Any(static s => s.IsEuropean), document.SignatureInternational) is { } european)
        {
            return european;
        }

        if (await externalInvitations.CheckSendingAsync(document.InvitedSigners.Count(static s => s.Status != SignerStatus.Signed), cancellationToken) is { } uninvited)
        {
            return uninvited;
        }

        var asked = decision is null ? document.Signers.Select(static s => s.UserId) : decision.Participants.Where(static p => p.IsPerson).Select(static p => p.UserId);
        return submissions.Count(me, document.Id, asked).Error;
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
