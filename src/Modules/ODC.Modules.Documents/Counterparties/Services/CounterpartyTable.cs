using ODC.Platform.Infrastructure.Reporting;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// The table of the directory of counterparties: the export and the template of the import have the same columns.
/// </summary>
internal static class CounterpartyTable
{
    /// <summary>
    /// Builds the table.
    /// </summary>
    /// <param name="title">What the file is, in the language of the reader.</param>
    /// <param name="rows">The rows (<see cref="RowOf"/>).</param>
    /// <param name="facts">The filters, or how the template is filled in.</param>
    /// <param name="isForImport">Whether the file is filled in and imported.</param>
    /// <returns>The table.</returns>
    public static ReportTable Of(string title, IReadOnlyList<IReadOnlyList<object?>> rows, IReadOnlyList<ReportFact> facts, bool isForImport = false)
        => new(title, Columns(), rows, facts, IsForImport: isForImport);

    /// <summary>
    /// The values of a row in the order of the columns.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <returns>The values.</returns>
    public static IReadOnlyList<object?> RowOf(CounterpartySheetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return [row.Kind, row.Name, row.ShortName, row.Code, row.Address, row.ContactName, row.Position, row.Email, row.Phone];
    }

    /// <summary>
    /// The columns in their order. A file keeps these names whatever the language of the interface, so what one person
    /// exported another one imports.
    /// </summary>
    /// <returns>The columns.</returns>
    private static ReportColumn[] Columns() =>
    [
        new("Вид"),
        new("Назва", Weight: 2),
        new("Коротка назва"),
        new("Код", ReportColumnKind.Code),
        new("Адреса", Weight: 1.5),
        new("Контактна особа"),
        new("Посада"),
        new("E-mail"),
        new("Телефон", ReportColumnKind.Code),
    ];
}
