using System.Globalization;
using System.Text.RegularExpressions;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// The rules of the own fields of document types: which definitions a type may have and which values a document of it.
/// </summary>
public static partial class DocumentFields
{
    /// <summary>
    /// How many fields a type may have.
    /// </summary>
    public const int MaxFields = 20;

    /// <summary>
    /// Maximum length of a key.
    /// </summary>
    public const int KeyMaxLength = 32;

    /// <summary>
    /// Maximum length of a label.
    /// </summary>
    public const int LabelMaxLength = 100;

    /// <summary>
    /// How many options a choice may offer.
    /// </summary>
    public const int MaxOptions = 50;

    /// <summary>
    /// Maximum length of an option.
    /// </summary>
    public const int OptionMaxLength = 100;

    /// <summary>
    /// The most characters of a text of one line.
    /// </summary>
    public const int TextMaxLength = 500;

    /// <summary>
    /// The most characters of a text of several lines, and so of any value.
    /// </summary>
    public const int MultilineMaxLength = 4000;

    /// <summary>
    /// The written form of a day.
    /// </summary>
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// The most characters of a written number: more digits than a number keeps would be rounded silently.
    /// </summary>
    private const int NumberMaxLength = 28;

    /// <summary>
    /// Checks and normalizes the fields of a type.
    /// </summary>
    /// <param name="fields">The definitions in the order of the fields.</param>
    /// <returns>The definitions to keep.</returns>
    public static IReadOnlyList<DocumentFieldDefinition> Define(IReadOnlyList<DocumentFieldDefinition> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count > MaxFields)
        {
            throw new DomainException(Texts.T("Вид документа може мати не більше {0} власних полів.", MaxFields));
        }

        var defined = new List<DocumentFieldDefinition>(fields.Count);
        foreach (var field in fields)
        {
            var normalized = Define(field);
            if (defined.Exists(f => f.Key == normalized.Key))
            {
                throw new DomainException(Texts.T("Ключ поля «{0}» повторюється. Кожне поле має мати власний ключ.", normalized.Key));
            }

            if (defined.Exists(f => string.Equals(f.Label, normalized.Label, StringComparison.OrdinalIgnoreCase)))
            {
                throw new DomainException(Texts.T("Поле «{0}» уже є. Назвіть поля по-різному.", normalized.Label));
            }

            if (normalized.Meaning is { } meaning && defined.Exists(f => f.Meaning == meaning))
            {
                throw new DomainException(Texts.T("Поле «{0}» має те саме значення, що й інше поле виду. Залиште його лише одному полю.", normalized.Label));
            }

            defined.Add(normalized);
        }

        return defined;
    }

    /// <summary>
    /// Checks the values of a document against the fields of its type. An empty value is no value.
    /// </summary>
    /// <param name="definitions">The fields of the type.</param>
    /// <param name="values">The values the author gave.</param>
    /// <returns>The values to keep, in the order of the fields.</returns>
    public static IReadOnlyList<DocumentFieldValue> Read(IReadOnlyList<DocumentFieldDefinition> definitions, IReadOnlyList<DocumentFieldInput> values)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(values);
        var given = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            if (!definitions.Any(d => d.Key == value.Key))
            {
                throw new DomainException(Texts.T("Обраний вид документа не має поля «{0}». Оновіть сторінку й заповніть поля ще раз.", value.Key));
            }

            if (!given.TryAdd(value.Key, value.Value))
            {
                throw new DomainException(Texts.T("Поле «{0}» надіслано двічі.", value.Key));
            }
        }

        var read = new List<DocumentFieldValue>(definitions.Count);
        foreach (var definition in definitions)
        {
            if (Read(definition, given.GetValueOrDefault(definition.Key)) is { } value)
            {
                read.Add(new DocumentFieldValue(definition.Key, definition.Label, definition.Kind, value));
            }
            else if (definition.IsRequired)
            {
                throw new DomainException(Texts.T("Поле «{0}» є обов'язковим.", definition.Label));
            }
        }

        return read;
    }

    /// <summary>
    /// A value as people read it, in the language of the interface.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public static string Display(DocumentFieldValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Kind switch
        {
            DocumentFieldKind.Flag => value.Value == "true" ? Texts.In("document-field", "Так") : Texts.In("document-field", "Ні"),
            DocumentFieldKind.Date when DateOnly.TryParseExact(value.Value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                => day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
            DocumentFieldKind.Number when decimal.TryParse(value.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                => number.ToString(CultureInfo.CurrentCulture),
            _ => value.Value,
        };
    }

    /// <summary>
    /// Checks and normalizes one definition.
    /// </summary>
    /// <param name="field">The definition.</param>
    /// <returns>The definition to keep.</returns>
    private static DocumentFieldDefinition Define(DocumentFieldDefinition field)
    {
        var label = Guard.Text(field.Label, LabelMaxLength, "Назва поля");
        var key = field.Key?.Trim() ?? string.Empty;
        if (key.Length > KeyMaxLength || !KeyPattern().IsMatch(key))
        {
            throw new DomainException(Texts.T("Ключ поля «{0}» має починатися з малої латинської літери й містити лише малі латинські літери, цифри та «_» (до {1} символів).", label, KeyMaxLength));
        }

        if (!Enum.IsDefined(field.Kind))
        {
            throw new DomainException(Texts.T("Оберіть тип поля «{0}».", label));
        }

        var longest = LongestOf(field.Kind);
        if (longest is { } most && field.MaxLength is { } length && (length < 1 || length > most))
        {
            throw new DomainException(Texts.T("Довжина поля «{0}» має бути від 1 до {1} символів.", label, most));
        }

        if (field.Meaning is { } meaning && !Fits(meaning, field.Kind))
        {
            throw new DomainException(Texts.T("Тип поля «{0}» не підходить до його значення: сума — число, дата — дата, номер — текст, валюта — текст або вибір.", label));
        }

        return new DocumentFieldDefinition(
            key,
            label,
            field.Kind,
            field.IsRequired,
            longest is null ? null : field.MaxLength,
            field.Kind == DocumentFieldKind.Choice ? OptionsOf(label, field.Options) : [],
            field.Meaning);
    }

    /// <summary>
    /// Whether a field of a kind can hold what it is said to mean.
    /// </summary>
    /// <param name="meaning">What it means.</param>
    /// <param name="kind">What it holds.</param>
    /// <returns>Whether it can.</returns>
    private static bool Fits(DocumentFieldMeaning meaning, DocumentFieldKind kind) => meaning switch
    {
        DocumentFieldMeaning.Number => kind == DocumentFieldKind.Text,
        DocumentFieldMeaning.Date => kind == DocumentFieldKind.Date,
        DocumentFieldMeaning.Amount => kind == DocumentFieldKind.Number,
        DocumentFieldMeaning.Currency => kind is DocumentFieldKind.Text or DocumentFieldKind.Choice,
        _ => false,
    };

    /// <summary>
    /// Checks and normalizes the options of a choice.
    /// </summary>
    /// <param name="label">The name of the field.</param>
    /// <param name="options">The options.</param>
    /// <returns>The options to keep.</returns>
    private static List<string> OptionsOf(string label, IReadOnlyList<string>? options)
    {
        var kept = (options ?? []).Select(static o => o?.Trim() ?? string.Empty).Where(static o => o.Length > 0).ToList();
        if (kept.Count == 0)
        {
            throw new DomainException(Texts.T("Додайте варіанти для поля «{0}».", label));
        }

        if (kept.Count > MaxOptions)
        {
            throw new DomainException(Texts.T("Поле «{0}» може мати не більше {1} варіантів.", label, MaxOptions));
        }

        if (kept.Exists(static o => o.Length > OptionMaxLength))
        {
            throw new DomainException(Texts.T("Варіант поля «{0}» не може бути довшим за {1} символів.", label, OptionMaxLength));
        }

        return kept.Distinct(StringComparer.OrdinalIgnoreCase).Count() == kept.Count
            ? kept
            : throw new DomainException(Texts.T("Варіанти поля «{0}» повторюються.", label));
    }

    /// <summary>
    /// Checks one value and brings it to its written form.
    /// </summary>
    /// <param name="definition">The field.</param>
    /// <param name="given">The value as it was sent.</param>
    /// <returns>The value, or <see langword="null"/> for none.</returns>
    private static string? Read(DocumentFieldDefinition definition, string? given)
    {
        var text = given?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return definition.Kind switch
        {
            DocumentFieldKind.Number => ReadNumber(definition, text),
            DocumentFieldKind.Date => ReadDate(definition, text),
            DocumentFieldKind.Choice => definition.Options.Contains(text, StringComparer.Ordinal)
                ? text
                : throw new DomainException(Texts.T("Оберіть значення поля «{0}» зі списку.", definition.Label)),
            DocumentFieldKind.Flag => ReadFlag(definition, text),
            _ => ReadText(definition, text),
        };
    }

    /// <summary>
    /// Checks a text: its length and, on one line, that it has no line breaks.
    /// </summary>
    /// <param name="definition">The field.</param>
    /// <param name="text">The text.</param>
    /// <returns>The text as it is kept.</returns>
    private static string ReadText(DocumentFieldDefinition definition, string text)
    {
        var normalized = text.ReplaceLineEndings("\n");
        if (definition.Kind == DocumentFieldKind.Text && normalized.Contains('\n', StringComparison.Ordinal))
        {
            throw new DomainException(Texts.T("Поле «{0}» має бути одним рядком.", definition.Label));
        }

        var longest = definition.MaxLength ?? LongestOf(definition.Kind) ?? TextMaxLength;
        return normalized.Length > longest
            ? throw new DomainException(Texts.T("Поле «{0}» не може бути довшим за {1} символів.", definition.Label, longest))
            : normalized;
    }

    /// <summary>
    /// Reads a number written with a point or a comma.
    /// </summary>
    /// <param name="definition">The field.</param>
    /// <param name="text">The text.</param>
    /// <returns>The number with a point.</returns>
    private static string ReadNumber(DocumentFieldDefinition definition, string text)
    {
        var written = text.Replace(',', '.');
        return written.Length <= NumberMaxLength
            && decimal.TryParse(written, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                ? number.ToString(CultureInfo.InvariantCulture)
                : throw new DomainException(Texts.T("Поле «{0}» має бути числом.", definition.Label));
    }

    /// <summary>
    /// Reads a day.
    /// </summary>
    /// <param name="definition">The field.</param>
    /// <param name="text">The text.</param>
    /// <returns>The day as <c>yyyy-MM-dd</c>.</returns>
    private static string ReadDate(DocumentFieldDefinition definition, string text)
        => DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day.ToString(DateFormat, CultureInfo.InvariantCulture)
            : throw new DomainException(Texts.T("Поле «{0}» має бути датою.", definition.Label));

    /// <summary>
    /// Reads a flag; a required one that is not set is no value.
    /// </summary>
    /// <param name="definition">The field.</param>
    /// <param name="text">The text.</param>
    /// <returns><c>true</c>, <c>false</c> or nothing.</returns>
    private static string? ReadFlag(DocumentFieldDefinition definition, string text)
    {
        if (!bool.TryParse(text, out var flag))
        {
            throw new DomainException(Texts.T("Поле «{0}» має бути позначкою «так» або «ні».", definition.Label));
        }

        if (flag)
        {
            return "true";
        }

        return definition.IsRequired ? null : "false";
    }

    /// <summary>
    /// The most characters a kind of field takes.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The length, or <see langword="null"/> for a kind that is no text.</returns>
    private static int? LongestOf(DocumentFieldKind kind) => kind switch
    {
        DocumentFieldKind.Text => TextMaxLength,
        DocumentFieldKind.Multiline => MultilineMaxLength,
        _ => null,
    };

    /// <summary>
    /// The form of a key.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("^[a-z][a-z0-9_]*\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyPattern();
}
