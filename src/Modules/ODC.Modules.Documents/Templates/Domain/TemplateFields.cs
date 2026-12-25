using System.Globalization;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Templates.Domain;

/// <summary>
/// The places a template of a type may hold: the type's own fields and what every document has. An own field wins over a
/// common one of the same key.
/// </summary>
public static class TemplateFields
{
    /// <summary>
    /// The title of the document.
    /// </summary>
    public const string Title = "title";

    /// <summary>
    /// The registration number.
    /// </summary>
    public const string Number = "number";

    /// <summary>
    /// The day of registration in digits.
    /// </summary>
    public const string Date = "date";

    /// <summary>
    /// The day of registration with the name of the month.
    /// </summary>
    public const string DateLong = "date_long";

    /// <summary>
    /// The full name of the author.
    /// </summary>
    public const string AuthorName = "author_name";

    /// <summary>
    /// The position of the author.
    /// </summary>
    public const string AuthorPosition = "author_position";

    /// <summary>
    /// The unit of the document.
    /// </summary>
    public const string Unit = "unit";

    /// <summary>
    /// The organization of the document.
    /// </summary>
    public const string Organization = "organization";

    /// <summary>
    /// How many signers of the route have places of their own.
    /// </summary>
    public const int MaxSigners = 5;

    /// <summary>
    /// The key of the name of a signer.
    /// </summary>
    /// <param name="number">The place of the signer among the signers of the route, from one.</param>
    /// <returns>The key.</returns>
    public static string SignerName(int number) => string.Create(CultureInfo.InvariantCulture, $"signer{number}_name");

    /// <summary>
    /// The key of the position of a signer.
    /// </summary>
    /// <param name="number">Which signer of the route, from one.</param>
    /// <returns>The key of the position.</returns>
    public static string SignerPosition(int number) => string.Create(CultureInfo.InvariantCulture, $"signer{number}_position");

    /// <summary>
    /// Lists what a template of a type may hold: the own fields first.
    /// </summary>
    /// <param name="fields">The own fields of the type.</param>
    /// <returns>The places.</returns>
    public static IReadOnlyList<TemplateField> Of(IReadOnlyList<DocumentFieldDefinition> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        List<TemplateField> all = [.. fields.Select(static f => new TemplateField(f.Key, f.Label))];
        var own = all.Select(static f => f.Key).ToHashSet(StringComparer.Ordinal);
        all.AddRange(Common().Where(f => !own.Contains(f.Key)));
        return all;
    }

    /// <summary>
    /// The places nothing fills in.
    /// </summary>
    /// <param name="placeholders">The places a file holds.</param>
    /// <param name="fields">The own fields of the type.</param>
    /// <returns>Those of them that are unknown, in their order.</returns>
    public static List<string> Unknown(IReadOnlyList<string> placeholders, IReadOnlyList<DocumentFieldDefinition> fields)
    {
        ArgumentNullException.ThrowIfNull(placeholders);
        var known = Of(fields).Select(static f => f.Key).ToHashSet(StringComparer.Ordinal);
        return [.. placeholders.Where(p => !known.Contains(p))];
    }

    /// <summary>
    /// Says which places of a template are unknown.
    /// </summary>
    /// <param name="unknown">The places.</param>
    /// <returns>The message.</returns>
    public static string UnknownMessage(IReadOnlyList<string> unknown)
        => Texts.T("Невідомі поля шаблону: {0}. Виправте їх у файлі шаблону й завантажте його ще раз.", string.Join(", ", unknown.Take(10).Select(static p => $"«{p}»")));

    /// <summary>
    /// What every document has.
    /// </summary>
    /// <returns>The common places.</returns>
    private static List<TemplateField> Common()
    {
        List<TemplateField> common =
        [
            new(Title, Texts.T("Назва документа")),
            new(Number, Texts.T("Реєстраційний номер")),
            new(Date, Texts.T("Дата реєстрації цифрами (25.12.2026)")),
            new(DateLong, Texts.T("Дата реєстрації словами (25 грудня 2026 року)")),
            new(AuthorName, Texts.T("Прізвище, ім'я та по батькові автора")),
            new(AuthorPosition, Texts.T("Посада автора")),
            new(Unit, Texts.T("Підрозділ документа")),
            new(Organization, Texts.T("Назва організації")),
        ];
        for (var number = 1; number <= MaxSigners; number++)
        {
            common.Add(new TemplateField(SignerName(number), Texts.T("Прізвище, ім'я та по батькові підписанта {0}", number)));
            common.Add(new TemplateField(SignerPosition(number), Texts.T("Посада підписанта {0}", number)));
        }

        return common;
    }
}
