using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;

/// <summary>
/// A place of a saved route as it is now: a person, a position or a group.
/// </summary>
/// <param name="Id">The account; the unit of a position, or the group.</param>
/// <param name="FullName">The full name, or null for a person nothing is known of here any more; the name of a position or
/// a group.</param>
/// <param name="Email">The e-mail address of a person who works here, else null.</param>
/// <param name="Position">The primary position; for a person of another organization, that organization.</param>
/// <param name="PhotoId">The profile photo, if uploaded.</param>
/// <param name="Role">What the route asks of them.</param>
/// <param name="CanTakePart">Whether a document may name them in this role now: a blocked person or one who left may not, nor a
/// position or a group that is gone.</param>
/// <param name="SourceKind">Whether the place is addressed to a person, a position or a group.</param>
/// <param name="RoleId">The role of a position.</param>
public sealed record SavedRouteParticipantDto(
    Guid Id,
    string? FullName,
    string? Email,
    string? Position,
    Guid? PhotoId,
    ParticipantRole Role,
    bool CanTakePart,
    RouteSourceKind SourceKind = RouteSourceKind.Person,
    Guid? RoleId = null);
