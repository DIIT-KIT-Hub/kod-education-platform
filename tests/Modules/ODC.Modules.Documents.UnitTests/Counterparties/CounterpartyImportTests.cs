using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;
using ODC.Modules.Documents.Counterparties.Queries.GetCounterparty;
using ODC.Modules.Documents.Counterparties.Queries.GetCounterpartyImportTemplate;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Counterparties;

/// <summary>
/// The import of counterparties from a workbook, its template and the export.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class CounterpartyImportTests(PostgresDatabase database) : CounterpartyTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The word for a legal entity.
    /// </summary>
    private const string Company = "Юридична особа";

    [Fact]
    public async Task A_trial_run_reports_and_saves_nothing_and_the_import_saves_every_row()
    {
        CounterpartySheetRow[] rows =
        [
            Row(Company, "ТОВ «Приклад»", Edrpou, "Петренко Іван", "ivan@example.com"),
            Row(Company, "ТОВ «Приклад»", Edrpou, "Коваль Олена", "olena@example.com"),
            Row("ФОП", "Мельник Андрій", TestTaxNumbers.Next()),
            Row("Фізична особа", "Шевчук Ніна", null),
        ];

        var trial = (await ImportAsync(dryRun: true, rows)).Ok();
        Assert.Equal((4, 3, 0, false, 0), (trial.TotalRows, trial.ToCreate, trial.ToUpdate, trial.Applied, trial.Errors.Count));
        Assert.Equal(0, await CountAsync());
        Assert.DoesNotContain(AuditActions.CounterpartiesImported, World.Audit.Actions());

        var report = (await ImportAsync(dryRun: false, rows)).Ok();
        Assert.Equal((3, 0, true), (report.ToCreate, report.ToUpdate, report.Applied));
        Assert.Equal(3, await CountAsync());
        Assert.Equal(["Петренко Іван", "Коваль Олена"], (await CardAsync(Edrpou)).Contacts.Select(static c => c.FullName));
        Assert.Single(World.Audit.Actions(), static a => a == AuditActions.CounterpartiesImported);
    }

    [Fact]
    public async Task A_second_import_updates_by_the_code_and_keeps_what_an_empty_cell_leaves_out()
    {
        (await AddAsync(Entity(contacts: [new("Коваль Олена", "Бухгалтер", "olena@example.com", null, "Телефонувати зранку")]) with { Address = "Київ", Note = "Постійний" })).Ok();

        var report = (await ImportAsync(dryRun: false, Row(Company, "ТОВ «Нова назва»", Edrpou, "Коваль Олена Петрівна", "olena@example.com") with { Phone = "+380501234567" })).Ok();
        Assert.Equal((0, 1), (report.ToCreate, report.ToUpdate));

        var card = await CardAsync(Edrpou);
        Assert.Equal(("ТОВ «Нова назва»", "Київ", "Постійний"), (card.Name, card.Address, card.Note));
        var contact = Assert.Single(card.Contacts);
        Assert.Equal(("Коваль Олена Петрівна", "Бухгалтер", "+380501234567", "Телефонувати зранку"), (contact.FullName, contact.Position, contact.Phone, contact.Note));
    }

    [Fact]
    public async Task Any_wrong_row_keeps_the_whole_file_out_and_every_one_is_named()
    {
        var report = (await ImportAsync(
            dryRun: false,
            Row(Company, "ТОВ «Приклад»", Edrpou),
            Row("Хтось", "Невідомий", null),
            Row(Company, "Без коду", null),
            Row(Company, "Хибний код", "14360571"),
            Row(Company, "Інша назва", Edrpou),
            Row("ФОП", "Без номера", null),
            Row("Фізична особа", "Хибна адреса", null, "Людина", "not an address"))).Ok();

        Assert.False(report.Applied);
        Assert.Equal([3, 4, 5, 6, 7, 8], report.Errors.Select(static e => e.Row));
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task The_zeros_a_spreadsheet_dropped_from_a_code_are_put_back()
    {
        (await ImportAsync(dryRun: false, Row(Company, "Установа", "32129"))).Ok();

        Assert.Equal("Установа", (await CardAsync("00032129")).Name);
    }

    [Fact]
    public async Task People_of_one_name_without_a_code_are_not_guessed()
    {
        var person = new CounterpartyData(CounterpartyKind.Individual, "Шевчук Ніна", null, null, null, null, []);
        (await AddAsync(person)).Ok();
        Assert.Equal(1, (await ImportAsync(dryRun: true, Row("Фізична особа", "шевчук ніна", null))).Ok().ToUpdate);

        (await AddAsync(person)).Ok();
        Assert.Equal(2, Assert.Single((await ImportAsync(dryRun: true, Row("Фізична особа", "Шевчук Ніна", null))).Ok().Errors).Row);
    }

    [Fact]
    public async Task Another_file_too_large_a_one_and_one_without_the_columns_or_rows_are_refused()
    {
        Assert.Equal(ErrorType.Validation, (await Keeper().SendAsync(new ImportCounterpartiesCommand(Upload("list.csv"), true))).Failure());
        Assert.Equal(ErrorType.Validation, (await Keeper().SendAsync(new ImportCounterpartiesCommand(Upload("list.xlsx"), true))).Failure());
        Assert.Equal(ErrorType.Validation, (await Keeper().SendAsync(new ImportCounterpartiesCommand(Upload("list.xlsx", length: ImportCounterpartiesHandler.MaxImportSize + 1), true))).Failure());
        Assert.Equal(ErrorType.Validation, (await ImportAsync(dryRun: true)).Failure());

        var columns = await WriteAsync(new ReportTable("Аркуш", [new ReportColumn("Назва")], [["ТОВ"]], []));
        Assert.Equal(ErrorType.Validation, (await SendAsync(columns, dryRun: true)).Failure());
    }

    [Fact]
    public async Task The_template_passes_the_import_as_it_is()
    {
        var file = (await Keeper().SendAsync(new GetCounterpartyImportTemplateQuery())).Ok();
        Assert.Equal("counterparties-import-template.xlsx", file.FileName);

        var report = (await SendAsync(await SavedFiles.BytesAsync(file), dryRun: true)).Ok();
        Assert.Empty(report.Errors);
        Assert.Equal((3, 2), (report.TotalRows, report.ToCreate));
    }

    [Fact]
    public async Task The_export_has_a_row_for_each_contact_neutralizes_formulas_and_is_audited_without_the_search()
    {
        (await AddAsync(Entity("=ТОВ", contacts: [new("Перша", null, null, null, null), new("Друга", null, null, null, null)]))).Ok();

        var file = (await Keeper().SendAsync(new ExportCounterpartiesQuery("тов", null, null))).Ok();
        var lines = (await SavedFiles.TextAsync(file)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.DoesNotContain("\"=ТОВ", lines[1], StringComparison.Ordinal);
        Assert.Contains("Перша", lines[1], StringComparison.Ordinal);
        Assert.Contains("Друга", lines[2], StringComparison.Ordinal);
        Assert.Equal("Експортовано контрагентів: 1", Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.CounterpartiesExported).Details);
    }

    [Fact]
    public async Task An_exported_workbook_reads_back_and_changes_nothing()
    {
        (await AddAsync(Entity(contacts: [new("Перша", null, "first@example.com", "+380501234567", null)]))).Ok();
        var file = (await Keeper().SendAsync(new ExportCounterpartiesQuery(null, CounterpartyKind.LegalEntity, null, ReportFormat.Xlsx))).Ok();
        var bytes = await SavedFiles.BytesAsync(file);

        var report = (await SendAsync(bytes, dryRun: true)).Ok();

        Assert.Empty(report.Errors);
        Assert.Equal((1, 0, 0, 1), (report.TotalRows, report.ToCreate, report.ToUpdate, report.Unchanged));
    }

    [Fact]
    public async Task The_directory_is_exported_as_a_pdf_too_without_the_searched_text()
    {
        (await AddAsync(Entity("ТОВ «Приклад»"))).Ok();

        var text = await SavedFiles.PdfTextAsync((await Keeper().SendAsync(new ExportCounterpartiesQuery("прикл", null, null, ReportFormat.Pdf))).Ok());

        Assert.True(SavedFiles.Holds(text, "ТОВ «Приклад»"));
        Assert.True(SavedFiles.Holds(text, "Пошук Так"));
        Assert.DoesNotContain("прикл", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A row of a file.
    /// </summary>
    /// <param name="kind">The word for the kind.</param>
    /// <param name="name">The name.</param>
    /// <param name="code">The code.</param>
    /// <param name="contact">The contact.</param>
    /// <param name="email">Their address.</param>
    /// <returns>The row.</returns>
    private static CounterpartySheetRow Row(string kind, string name, string? code, string? contact = null, string? email = null)
        => new(0, kind, name, null, code, null, contact, null, email, null);

    /// <summary>
    /// Imports a workbook with these rows.
    /// </summary>
    /// <param name="dryRun">Whether to only check it.</param>
    /// <param name="rows">The rows.</param>
    /// <returns>The report.</returns>
    private async Task<Result<CounterpartyImportReportDto>> ImportAsync(bool dryRun, params CounterpartySheetRow[] rows)
        => await SendAsync(await WriteAsync(CounterpartyTable.Of("Контрагенти", Array.ConvertAll(rows, CounterpartyTable.RowOf), [])), dryRun);

    /// <summary>
    /// Writes a workbook as the cabinet does.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The bytes.</returns>
    private async Task<byte[]> WriteAsync(ReportTable table)
        => await SavedFiles.BytesAsync((await Keeper().Get<IReportWriter>().WriteAsync(table, ReportFormat.Xlsx, "counterparties", Token)).Ok());

    /// <summary>
    /// Imports a workbook.
    /// </summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="dryRun">Whether to only check it.</param>
    /// <returns>The report.</returns>
    private Task<Result<CounterpartyImportReportDto>> SendAsync(byte[] workbook, bool dryRun)
        => Keeper().SendAsync(new ImportCounterpartiesCommand(new FileUpload(new MemoryStream(workbook), "counterparties.xlsx", "application/octet-stream", workbook.Length), dryRun));

    /// <summary>
    /// Counts what the directory holds.
    /// </summary>
    /// <returns>The number.</returns>
    private async Task<int> CountAsync()
    {
        await using var db = World.OpenContext();
        return await db.Counterparties.CountAsync(Token);
    }

    /// <summary>
    /// Reads the counterparty with a code.
    /// </summary>
    /// <param name="edrpou">The code.</param>
    /// <returns>Its card.</returns>
    private async Task<CounterpartyDetailsDto> CardAsync(string edrpou)
    {
        await using var db = World.OpenContext();
        var id = await db.Counterparties.Where(c => c.Edrpou == edrpou).Select(static c => c.Id).SingleAsync(Token);
        return (await Keeper().SendAsync(new GetCounterpartyQuery(id))).Ok();
    }
}
