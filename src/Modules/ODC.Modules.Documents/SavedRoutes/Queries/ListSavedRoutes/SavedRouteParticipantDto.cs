using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;

/// <summary>
/// A person of a saved route as they are now.
/// </summary>
/// <param name="Id">The account.</param>
/// <param name="FullName">The full name, or null for a person nothing is known of here any more.</param>
/// <param name="Email">The e-mail address of a person who works here, else null.</param>
/// <param name="Position">The primary position; for a person of another organization, that organization.</param>
/// <param name="PhotoId">The profile photo, if uploaded.</param>
/// <param name="Role">What the route asks of them.</param>
/// <param name="CanTakePart">Whether a document may name them in this role now: a blocked person or one who left may not.</param>
public sealed record SavedRouteParticipantDto(Guid Id, string? FullName, string? Email, string? Position, Guid? PhotoId, ParticipantRole Role, bool CanTakePart);
