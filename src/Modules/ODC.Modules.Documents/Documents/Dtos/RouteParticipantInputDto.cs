using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// A person of a route as an author sends it.
/// </summary>
public sealed class RouteParticipantInputDto
{
    /// <summary>
    /// Gets or sets the person's account.
    /// </summary>
    [Display(Name = "Учасник маршруту")]
    [Required]
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets what the route asks of them.
    /// </summary>
    [Display(Name = "Роль учасника")]
    [Required]
    public ParticipantRole? Role { get; set; }
}
