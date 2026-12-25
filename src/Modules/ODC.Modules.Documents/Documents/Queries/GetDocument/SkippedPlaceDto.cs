using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A place of a skipped stage.
/// </summary>
/// <param name="Name">The person, the position or the group; <see langword="null"/> for a person nothing is known of here.</param>
/// <param name="Role">What the stage would have asked of them.</param>
public sealed record SkippedPlaceDto(string? Name, ParticipantRole Role);
