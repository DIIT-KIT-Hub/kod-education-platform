using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// A place of a route as an author sends it: a person, a position (a unit and a role) or a group.
/// </summary>
public sealed class RouteParticipantInputDto
{
    /// <summary>
    /// Gets or sets the person's account; left out for a position and a group.
    /// </summary>
    [Display(Name = "Учасник маршруту")]
    public Guid? UserId { get; set; }

    /// <summary>
    /// Gets or sets whom the place is addressed to (a person when left out).
    /// </summary>
    [Display(Name = "Адресат етапу")]
    public RouteSourceKind? SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the unit of the position, or the group.
    /// </summary>
    [Display(Name = "Посада або група")]
    public Guid? SourceId { get; set; }

    /// <summary>
    /// Gets or sets the role of the position.
    /// </summary>
    [Display(Name = "Роль посади")]
    public Guid? RoleId { get; set; }

    /// <summary>
    /// Gets or sets what the route asks of them.
    /// </summary>
    [Display(Name = "Роль учасника")]
    [Required]
    public ParticipantRole? Role { get; set; }

    /// <summary>
    /// Reads the place. A position or a group without all it needs is refused by the domain, and a person left out by the
    /// check of the participants.
    /// </summary>
    /// <returns>The place.</returns>
    public RouteParticipant ToParticipant()
        => SourceKind is { } kind and not RouteSourceKind.Person
            ? new RouteParticipant(Guid.Empty, Role!.Value, new RouteAddress(kind, SourceId ?? Guid.Empty, RoleId, string.Empty))
            : new RouteParticipant(UserId ?? Guid.Empty, Role!.Value);
}
