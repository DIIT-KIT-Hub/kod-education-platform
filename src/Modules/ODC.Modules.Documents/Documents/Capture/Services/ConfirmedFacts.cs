using System.Globalization;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// What people entered into the fields of a document whose meaning the cabinet knows. Only these are compared, never what
/// was read in a file.
/// </summary>
/// <param name="Number">The number of the other side.</param>
/// <param name="Day">The day.</param>
/// <param name="Amount">The whole amount.</param>
/// <param name="Currency">The code of its currency.</param>
internal sealed record ConfirmedFacts(string? Number, DateOnly? Day, decimal? Amount, string? Currency)
{
    /// <summary>
    /// Reads them.
    /// </summary>
    /// <param name="definitions">The fields of the type.</param>
    /// <param name="values">The values of the document.</param>
    /// <returns>The facts, each only when it is filled in.</returns>
    public static ConfirmedFacts Of(IReadOnlyList<DocumentFieldDefinition> definitions, IReadOnlyList<DocumentFieldValue> values)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(values);
        var number = Find(DocumentFieldMeaning.Number, DocumentFieldKind.Text);
        var day = Find(DocumentFieldMeaning.Date, DocumentFieldKind.Date);
        var amount = Find(DocumentFieldMeaning.Amount, DocumentFieldKind.Number);
        var currency = Find(DocumentFieldMeaning.Currency, DocumentFieldKind.Text) ?? Find(DocumentFieldMeaning.Currency, DocumentFieldKind.Choice);
        return new ConfirmedFacts(
            number?.Trim(),
            DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var read) ? read : null,
            decimal.TryParse(amount, NumberStyles.Float, CultureInfo.InvariantCulture, out var sum) ? sum : null,
            currency is null ? null : CodeOf(currency));

        string? Find(DocumentFieldMeaning meaning, DocumentFieldKind kind)
            => definitions.FirstOrDefault(d => d.Meaning == meaning) is { } definition
                ? values.FirstOrDefault(v => v.Key == definition.Key && v.Kind == kind)?.Value
                : null;
    }

    /// <summary>
    /// The code of a currency an organization writes in its own way.
    /// </summary>
    /// <param name="currency">What was entered.</param>
    /// <returns>The code, or the text itself.</returns>
    private static string CodeOf(string currency) => currency.Trim().TrimEnd('.').ToUpperInvariant() switch
    {
        "ГРН" or "ГРИВНЯ" or "₴" => "UAH",
        "$" => "USD",
        "€" => "EUR",
        var code => code,
    };
}
