namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A place of a skipped stage. A person is kept by the identifier alone: their name is read from their profile.
/// </summary>
/// <param name="UserId">The person; empty for a position or a group.</param>
/// <param name="Role">What the stage asks of them.</param>
/// <param name="Address">The position or the group, or <see langword="null"/> for a person.</param>
public sealed record SkippedPlace(Guid UserId, ParticipantRole Role, RouteAddress? Address = null);
