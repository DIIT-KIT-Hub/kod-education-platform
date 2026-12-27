using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// A word or a phrase by which a type is recognized in the text of a file. The signs only propose a type: the author
/// chooses it.
/// </summary>
/// <param name="Text">The word or the phrase, whatever its case.</param>
/// <param name="Place">Where it counts.</param>
/// <param name="Weight">How much it says for the type, or against it when negative.</param>
public sealed record TypeSign(string Text, TypeSignPlace Place, int Weight)
{
    /// <summary>
    /// How many signs a type may have.
    /// </summary>
    public const int MaxPerType = 20;

    /// <summary>
    /// Maximum length of a sign.
    /// </summary>
    public const int TextMaxLength = 100;

    /// <summary>
    /// The greatest weight, for the type or against it.
    /// </summary>
    public const int MaxWeight = 3;

    /// <summary>
    /// Checks and normalizes the signs of a type.
    /// </summary>
    /// <param name="signs">The signs as they were given.</param>
    /// <returns>The signs to keep.</returns>
    /// <exception cref="DomainException">There are too many, one repeats or has no weight.</exception>
    public static IReadOnlyList<TypeSign> Define(IReadOnlyList<TypeSign> signs)
    {
        ArgumentNullException.ThrowIfNull(signs);
        if (signs.Count > MaxPerType)
        {
            throw new DomainException(Texts.T("Вид документа може мати не більше {0} ознак.", MaxPerType));
        }

        var defined = new List<TypeSign>(signs.Count);
        foreach (var sign in signs)
        {
            var text = Guard.Text(sign.Text, TextMaxLength, "Ознака виду");
            if (sign.Weight is 0 or < -MaxWeight or > MaxWeight)
            {
                throw new DomainException(Texts.T("Вага ознаки «{0}» має бути від 1 до {1} або від -{1} до -1.", text, MaxWeight));
            }

            if (defined.Exists(s => string.Equals(s.Text, text, StringComparison.OrdinalIgnoreCase)))
            {
                throw new DomainException(Texts.T("Ознака «{0}» повторюється.", text));
            }

            defined.Add(sign with { Text = text });
        }

        return defined;
    }

    /// <summary>
    /// The sign as the audit trail writes it.
    /// </summary>
    /// <returns>The words with the place and the weight.</returns>
    public override string ToString() => $"«{Text}» ({Place}, {Weight})";
}
