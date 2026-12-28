using ODC.SharedKernel.Localization;

namespace ODC.SharedKernel.Domain;

/// <summary>
/// Small set of invariant checks that throw <see cref="DomainException"/> with user-facing messages (in the interface language).
/// </summary>
public static class Guard
{
    /// <summary>
    /// Ensures that <paramref name="value"/> is not empty and does not exceed <paramref name="maxLength"/>.
    /// </summary>
    /// <param name="value">The value to check.</param>
    /// <param name="maxLength">The maximum allowed length.</param>
    /// <param name="fieldName">The user-facing (Ukrainian, translated here) name of the field.</param>
    /// <returns>The trimmed value.</returns>
    public static string Text(string? value, int maxLength, string fieldName)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(Texts.T("Поле «{0}» є обов'язковим.", Texts.T(fieldName)));
        }

        return trimmed.Length > maxLength
            ? throw new DomainException(Texts.T("Поле «{0}» не може бути довшим за {1} символів.", Texts.T(fieldName), maxLength))
            : trimmed;
    }

    /// <summary>
    /// The name of a file a person sent, as it is kept and shown: without a path, control characters and the marks that
    /// change the direction of the text after them (security test of 2026-12-28, S10-04: a name with U+202E before
    /// «fdp.docx» reads as one that ends in «xcod.pdf», another kind of file than its extension gives).
    /// </summary>
    /// <param name="value">The name as it came.</param>
    /// <param name="maxLength">The maximum allowed length.</param>
    /// <returns>The name.</returns>
    public static string FileName(string? value, int maxLength)
    {
        var name = Path.GetFileName(value ?? string.Empty);
        var shown = string.Concat(name.Where(static c => !char.IsControl(c) && !IsDirectionMark(c)));
        return Text(shown, maxLength, "Назва файлу");
    }

    /// <summary>
    /// Validates and normalizes a machine-readable code used in imports and seeding (e.g. <c>HR</c>, <c>DEPARTMENT</c>).
    /// </summary>
    /// <param name="value">The raw code.</param>
    /// <param name="maxLength">The maximum allowed length.</param>
    /// <returns>The upper-case code of latin letters, digits, «-» and «_».</returns>
    public static string Code(string? value, int maxLength)
    {
        var code = Text(value, maxLength, "Код").ToUpperInvariant();
        return code.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? code
            : throw new DomainException(Texts.T("Код може містити лише латинські літери, цифри, «-» та «_»."));
    }

    /// <summary>
    /// Normalizes an optional text value: trims it, converts blanks to <see langword="null"/> and checks the length.
    /// </summary>
    /// <param name="value">The value to check.</param>
    /// <param name="maxLength">The maximum allowed length.</param>
    /// <param name="fieldName">The user-facing (Ukrainian, translated here) name of the field.</param>
    /// <returns>The trimmed value or <see langword="null"/>.</returns>
    public static string? OptionalText(string? value, int maxLength, string fieldName)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > maxLength
            ? throw new DomainException(Texts.T("Поле «{0}» не може бути довшим за {1} символів.", Texts.T(fieldName), maxLength))
            : trimmed;
    }

    /// <summary>
    /// Whether a character is a mark of the bidirectional algorithm: it shows nothing itself and changes the order the
    /// characters around it are drawn in (the Arabic letter mark, the left-to-right and right-to-left marks, the
    /// embeddings, overrides and isolates with their ends).
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns>True for such a mark.</returns>
    private static bool IsDirectionMark(char c)
        => c is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');
}
