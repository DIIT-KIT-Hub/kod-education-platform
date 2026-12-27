using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.DocumentTypes.Dtos;

/// <summary>
/// A sign of a type as an administrator sends it.
/// </summary>
/// <param name="Text">The word or the phrase.</param>
/// <param name="Place">Where it counts.</param>
/// <param name="Weight">From 1 to 3 for the type, from -3 to -1 against it.</param>
public sealed record TypeSignInputDto(
    [Display(Name = "Ознака виду")][Required][MaxLength(TypeSign.TextMaxLength)] string Text,
    [Display(Name = "Місце ознаки")][Required] TypeSignPlace? Place,
    int Weight)
{
    /// <summary>
    /// Reads the signs of a request (their annotations have been checked; a JSON <c>null</c> among them is left out).
    /// </summary>
    /// <param name="signs">The signs as they were sent.</param>
    /// <returns>The signs, or <see langword="null"/> when none were sent at all.</returns>
    public static IReadOnlyList<TypeSign>? Read(IEnumerable<TypeSignInputDto>? signs)
        => signs is null ? null : [.. signs.OfType<TypeSignInputDto>().Select(static s => new TypeSign(s.Text, s.Place!.Value, s.Weight))];
}
