using System.Globalization;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Writes values as the pages of the cabinet show them, for the facts of a file (a cell of a table keeps its own type).
/// </summary>
public static class ReportValues
{
    /// <summary>
    /// How many bytes a kilobyte has.
    /// </summary>
    private const double Kilobyte = 1024;

    /// <summary>
    /// A day («25.10.2026», «25 Oct 2026»).
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text.</returns>
    public static string Day(DateOnly day) => day.ToString(DayFormat(), CultureInfo.InvariantCulture);

    /// <summary>
    /// The Kyiv day of a moment.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text.</returns>
    public static string Day(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).ToString(DayFormat(), CultureInfo.InvariantCulture);

    /// <summary>
    /// A moment in Kyiv time («25.10.2026, 14:05», «25 Oct 2026, 14:05»).
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text.</returns>
    public static string Moment(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).ToString($"{DayFormat()}, HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// The size of a file («1,5 МБ»).
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The text.</returns>
    public static string Size(long bytes)
    {
        if (bytes < Kilobyte)
        {
            return Texts.T("{0} Б", bytes.ToString(CultureInfo.CurrentCulture));
        }

        var kilobytes = bytes / Kilobyte;
        return kilobytes < Kilobyte
            ? Texts.T("{0} КБ", kilobytes.ToString("0.#", CultureInfo.CurrentCulture))
            : Texts.T("{0} МБ", (kilobytes / Kilobyte).ToString("#,0.#", CultureInfo.CurrentCulture));
    }

    /// <summary>
    /// How the language of the reader writes a day.
    /// </summary>
    /// <returns>The format.</returns>
    private static string DayFormat() => Languages.Current == Languages.English ? "d MMM yyyy" : "dd.MM.yyyy";
}
