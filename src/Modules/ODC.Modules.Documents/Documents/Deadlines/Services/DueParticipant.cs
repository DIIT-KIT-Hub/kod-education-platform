namespace ODC.Modules.Documents.Documents.Deadlines.Services;

/// <summary>
/// A participant it is time to remind.
/// </summary>
/// <param name="SignerId">The step of the route.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="UserId">The person.</param>
/// <param name="DueAt">The deadline.</param>
internal sealed record DueParticipant(Guid SignerId, Guid DocumentId, Guid UserId, DateTimeOffset DueAt);
