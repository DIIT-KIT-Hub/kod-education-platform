using System.Text;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// The rows of people made of an uploaded table: Ukrainian or English headers, wherever they stand, and the numbers of the
/// rows the person sees. How a file is read is <c>TableReaderTests</c>' (ODC.Platform.UnitTests), what the cabinet writes
/// <see cref="UserTableTests"/>'.
/// </summary>
public sealed class UserSpreadsheetTests
{
    [Fact]
    public void Columns_are_found_by_their_English_names_in_any_order()
    {
        var row = Assert.Single(Rows(["role", "first name", "Comment", "LAST NAME", "e-mail"], ["employee", "Олег", "x", "Бондар", "a@example.com"]));

        Assert.Equal(new UserSheetRow(2, "a@example.com", "Бондар", "Олег", null, null, null, "employee", null, null), row);
    }

    [Theory]
    [InlineData("РНОКПП")]
    [InlineData("ІПН")]
    [InlineData("tax number")]
    public void The_taxpayer_number_column_is_read_under_its_usual_names(string header)
        => Assert.Equal("1234567899", Assert.Single(Rows(["Email", "Прізвище", "Ім'я", header], ["a@example.com", "Бондар", "Олег", " 1234567899 "])).TaxNumber);

    [Theory]
    [InlineData("Ім'я")]
    [InlineData("Імʼя")]
    [InlineData("Ім’я")]
    public void The_apostrophe_of_a_header_may_be_any(string header)
        => Assert.Equal("Олег", Assert.Single(Rows(["Email", "Прізвище", header], ["a@example.com", "Бондар", "Олег"])).FirstName);

    [Fact]
    public void Cells_are_trimmed_empty_rows_are_passed_over_and_the_others_keep_their_numbers()
    {
        var rows = Rows(["Email", "Прізвище", "Ім'я", "Посада"], ["a@example.com", " Бондар ", "Олег", "Начальник"], [string.Empty, " ", string.Empty, string.Empty], ["b@example.com", "Коваль", "Олена", " "], ["c@example.com"]);

        Assert.Equal([2, 4, 5], rows.Select(static row => row.RowNumber));
        Assert.Equal(("Бондар", "Начальник"), (rows[0].LastName, rows[0].PositionTitle));
        Assert.Null(rows[1].PositionTitle);

        // A row that ends early has nothing in the other columns: the import says what is missing.
        Assert.Equal((string.Empty, string.Empty), (rows[2].LastName, rows[2].FirstName));
    }

    [Fact]
    public void A_title_above_the_header_and_a_table_lower_on_the_sheet_change_no_row_number()
    {
        var table = new UploadedTable(3, [["Користувачі"], [string.Empty], ["Email", "Прізвище", "Ім'я"], ["a@example.com", "Бондар", "Олег"]]);

        Assert.Equal(6, Assert.Single(UserSpreadsheet.Map(table).Ok()).RowNumber);
    }

    [Fact]
    public void A_file_without_the_required_columns_is_refused_naming_them()
    {
        var result = UserSpreadsheet.Map(new UploadedTable(1, [["Email", "Телефон"], ["a@example.com", "1"]]));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Equal("У файлі немає обов'язкових стовпців: Прізвище, Ім'я. Додайте їх або візьміть шаблон.", result.Error?.Message);
    }

    [Fact]
    public void A_file_without_rows_has_none() => Assert.Empty(UserSpreadsheet.Map(new UploadedTable(1, [])).Ok());

    [Fact]
    public async Task A_file_with_more_than_ten_thousand_people_is_refused_and_one_of_ten_thousand_is_read()
    {
        var text = new StringBuilder("Email;Прізвище;Ім'я\n");
        for (var i = 0; i < 10_000; i++)
        {
            text.Append('u').Append(i).Append("@example.com;Т;К\n");
        }

        Assert.Equal(10_000, (await ReadAsync(text.ToString())).Ok().Count);
        var refused = await ReadAsync(text.Append("one@example.com;Т;К\n").ToString());

        Assert.Equal(ErrorType.Validation, refused.Failure());
        Assert.Equal("Файл містить більше 10000 рядків.", refused.Error?.Message);
    }

    /// <summary>
    /// Makes the rows of a table that begins at the first row.
    /// </summary>
    /// <param name="table">The rows of the table.</param>
    /// <returns>The people.</returns>
    private static IReadOnlyList<UserSheetRow> Rows(params string[][] table) => UserSpreadsheet.Map(new UploadedTable(1, table)).Ok();

    /// <summary>
    /// Reads a CSV file as the import does.
    /// </summary>
    /// <param name="text">The file.</param>
    /// <returns>The rows or the refusal.</returns>
    private static async Task<Result<IReadOnlyList<UserSheetRow>>> ReadAsync(string text)
    {
        using var lane = new SpreadsheetLane();
        using var content = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return await new UserSpreadsheet(new LocalTableReader(lane)).ReadAsync(content, content.Length, SpreadsheetFormat.Csv, TestContext.Current.CancellationToken);
    }
}
