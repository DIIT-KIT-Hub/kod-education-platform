using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Services;

namespace ODC.Modules.Documents.Acquaintance.Dtos;

/// <summary>
/// What a part of the recipients of a round is chosen by.
/// </summary>
/// <param name="Kind">A unit, a position, a group or a person.</param>
/// <param name="Id">The unit (of a position too), the group or the person.</param>
/// <param name="RoleId">The role of a position.</param>
/// <param name="WithSubUnits">Whether the units inside the unit count too.</param>
public sealed record AcquaintanceRecipientDto(
    [Display(Name = "Вид отримувача")][Required] AcquaintanceSourceKind? Kind,
    [Display(Name = "Отримувач")][Required] Guid? Id,
    [Display(Name = "Роль")] Guid? RoleId = null,
    [Display(Name = "Разом із підпорядкованими")] bool? WithSubUnits = null)
{
    /// <summary>
    /// The most parts one request names.
    /// </summary>
    public const int MaxChoices = 300;

    /// <summary>
    /// The choice the request makes.
    /// </summary>
    /// <param name="recipients">Its parts, already validated.</param>
    /// <returns>The choice.</returns>
    public static List<RecipientChoice> ToChoices(IReadOnlyList<AcquaintanceRecipientDto> recipients)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        return recipients.Select(static r => new RecipientChoice(r.Kind!.Value, r.Id!.Value, r.RoleId, r.WithSubUnits ?? false)).Distinct().ToList();
    }
}
