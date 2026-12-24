using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A participant of a document's route.
/// </summary>
/// <param name="UserId">The participant's user identifier.</param>
/// <param name="FullName">The full name.</param>
/// <param name="Position">The primary position.</param>
/// <param name="Role">What the route asks of them.</param>
/// <param name="Status">The decision state.</param>
/// <param name="DecidedAt">The decision moment (of someone who is only told of the document: when they were).</param>
/// <param name="Comment">The comment (the reason of a refusal, or what an approver added).</param>
/// <param name="PhotoId">The profile photo.</param>
/// <param name="WaitingSince">Since when the document waits for them (only while it does).</param>
public sealed record DocumentParticipantDto(
    Guid UserId,
    string FullName,
    string? Position,
    ParticipantRole Role,
    SignerStatus Status,
    DateTimeOffset? DecidedAt,
    string? Comment,
    Guid? PhotoId,
    DateTimeOffset? WaitingSince);
