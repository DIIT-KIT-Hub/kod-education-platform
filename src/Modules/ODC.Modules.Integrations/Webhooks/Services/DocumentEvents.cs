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
    /// <returns>The names, in the order they are told.</returns>
    public static IReadOnlyList<string> Of(DocumentSigningFactsDto document, Guid actorId, DateTimeOffset occurredAt)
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

        var completed = document.CompletedAt is { } completedAt && completedAt <= occurredAt + SameRequest;
        if (byAuthor && occurredAt - submittedAt <= SameRequest)
        {
            // A corrected document whose signatures all still stand is signed the moment it is sent.
            return completed && document.Stage == DocumentSigningStage.Signed ? [WebhookEvents.Submitted, WebhookEvents.Completed] : [WebhookEvents.Submitted];
        }

        return document.Stage switch
        {
            DocumentSigningStage.Rejected when completed => [WebhookEvents.Refused],
            DocumentSigningStage.Signed when completed => [WebhookEvents.Signed, WebhookEvents.Completed],
            _ => [WebhookEvents.Signed],
        };
    }
}
