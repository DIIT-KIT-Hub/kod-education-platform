using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.People.Users.Dtos;

/// <summary>
/// A position to assign to a user.
/// </summary>
/// <param name="UnitId">The unit identifier.</param>
/// <param name="RoleId">The role identifier.</param>
/// <param name="Title">The official position title.</param>
/// <param name="IsPrimary">Whether this is the main position.</param>
public sealed record PositionInputDto(
    Guid UnitId,
    Guid RoleId,
    string? Title,
    [Display(Name = "Основна посада")][Required] bool? IsPrimary);
