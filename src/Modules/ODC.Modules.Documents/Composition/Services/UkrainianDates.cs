using System.Globalization;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// The dates of an official document. The names of the months are written out here, so a change of the system's language
/// data changes no document.
/// </summary>
internal static class UkrainianDates
{
    /// <summary>
    /// The months in the genitive.
    /// </summary>
    private static readonly string[] Months =
    [
        "січня",
        "лютого",
        "березня",
        "квітня",
        "травня",
        "червня",
        "липня",
        "серпня",
        "вересня",
        "жовтня",
        "листопада",
        "грудня",
    ];

    /// <summary>
    /// Writes a day in digits: <c>25.12.2026</c>.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text.</returns>
    public static string Short(DateOnly day) => day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes a day with the name of its month: <c>25 грудня 2026 року</c>.
    /// </summary>
    /// <param name="day">The day to write.</param>
    /// <returns>The words.</returns>
    public static string Long(DateOnly day) => string.Create(CultureInfo.InvariantCulture, $"{day.Day} {Months[day.Month - 1]} {day.Year} року");
}
