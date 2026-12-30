using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Reporting;

namespace ODC.Modules.People.Users.Services;

/// <summary>
/// The table of the users: the export and the template of the import have the same columns.
/// </summary>
internal static class UserTable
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
    public static IReadOnlyList<object?> RowOf(UserSheetRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return [row.Email, row.LastName, row.FirstName, row.MiddleName, row.PhoneNumber, row.UnitCode, row.RoleCode, row.PositionTitle, row.Status, row.TaxNumber];
    }

    /// <summary>
    /// The columns in their order. A file keeps these names whatever the language of the interface, so what one person
    /// exported another one imports; the codes and the phones are never numbers.
    /// </summary>
    /// <returns>The columns.</returns>
    private static ReportColumn[] Columns() =>
    [
        new("Email", Weight: 1.5),
        new("Прізвище"),
        new("Ім'я"),
        new("По батькові"),
        new("Телефон", ReportColumnKind.Code),
        new("Код підрозділу", ReportColumnKind.Code),
        new("Код ролі", ReportColumnKind.Code),
        new("Посада", Weight: 1.5),
        new("Статус"),
        new("РНОКПП", ReportColumnKind.Code),
    ];
}
