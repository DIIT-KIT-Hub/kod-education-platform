using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.DocumentTypes.Dtos;

/// <summary>
/// A sign by which a type is recognized in a file.
/// </summary>
/// <param name="Text">The word or the phrase.</param>
/// <param name="Place">Where it counts.</param>
/// <param name="Weight">How much it says for the type, or against it when negative.</param>
public sealed record TypeSignDto(string Text, TypeSignPlace Place, int Weight)
{
    /// <summary>
    /// The signs of a type.
    /// </summary>
    /// <param name="signs">The signs.</param>
    /// <returns>The same signs in their order.</returns>
    public static IReadOnlyList<TypeSignDto> Of(IEnumerable<TypeSign> signs) => [.. signs.Select(static s => new TypeSignDto(s.Text, s.Place, s.Weight))];
}
