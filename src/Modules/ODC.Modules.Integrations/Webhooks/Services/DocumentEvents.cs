using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Integrations.Webhooks.Domain;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// Turns the one internal event of a document's signing (<c>DocumentSigningProgressed</c>: who acted, on which document) into
/// the public ones, by where the document stands when it is delivered. This is the only place that knows the relation.
/// </summary>
/// <remarks>
/// A delivery that comes late sees a document that moved on: an event of an earlier sending is told by nothing, since a newer
/// one of the same document follows it. The other system reads the state from the event, never the history from their number.
/// </remarks>
internal static class DocumentEvents
{
    /// <summary>
    /// How far the moment of a sending and that of its event lie apart: they are taken in one request.
    /// </summary>
    public static readonly TimeSpan SameRequest = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Names the public events of a progress.
    /// </summary>
    /// <param name="document">Where the document stands now.</param>
    /// <param name="actorId">Who acted.</param>
    /// <param name="occurredAt">When.</param>
    /// <param name="step">What they did, when the message says so (one written before the step was recorded does not: it is
    /// read from where the document stands, and an approval or an acknowledgement is told as a signature).</param>
    /// <returns>The names, in the order they are told.</returns>
    public static IReadOnlyList<string> Of(DocumentSigningFactsDto document, Guid actorId, DateTimeOffset occurredAt, DocumentProgressStep? step = null)
    {
        var byAuthor = actorId == document.AuthorId;
        if (document.SubmittedAt is not { } submittedAt)
        {
            return byAuthor ? [WebhookEvents.Withdrawn] : [];
        }

        if (submittedAt > occurredAt + SameRequest)
        {
            return [];
        }

        // An act of annulment its author takes back does not return to the drafts: it keeps the moment it was sent.
        if (step == DocumentProgressStep.Withdrawn)
        {
            return [WebhookEvents.Withdrawn];
        }

        var completed = document.CompletedAt is { } completedAt && completedAt <= occurredAt + SameRequest;
        var finished = completed && document.Stage is DocumentSigningStage.Signed or DocumentSigningStage.Approved or DocumentSigningStage.Annulled;
        var sending = step is null ? byAuthor && occurredAt - submittedAt <= SameRequest : step == DocumentProgressStep.Sent;
        if (sending)
        {
            // A corrected document whose signatures all still stand is signed the moment it is sent.
            return finished ? [WebhookEvents.Submitted, WebhookEvents.Completed] : [WebhookEvents.Submitted];
        }

        // Another person is asked now: no decision another system waits for.
        if (step == DocumentProgressStep.HandedOver)
        {
            return finished ? [WebhookEvents.Completed] : [];
        }

        if (completed && document.Stage == DocumentSigningStage.Rejected)
        {
            return [WebhookEvents.Refused];
        }

        var action = step switch
        {
            DocumentProgressStep.Approved => WebhookEvents.Approved,
            DocumentProgressStep.Acknowledged => WebhookEvents.Acknowledged,
            DocumentProgressStep.Sealed => WebhookEvents.Sealed,
            _ => WebhookEvents.Signed,
        };
        return finished ? [action, WebhookEvents.Completed] : [action];
    }
}
