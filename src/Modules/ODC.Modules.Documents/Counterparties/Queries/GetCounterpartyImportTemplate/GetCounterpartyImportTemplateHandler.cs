using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.GetCounterpartyImportTemplate;

/// <summary>
/// Writes the sample rows: a legal entity with two contacts and an entrepreneur (made up, their codes only pass the check).
/// </summary>
/// <param name="writer">Writes the file.</param>
internal sealed class GetCounterpartyImportTemplateHandler(IReportWriter writer) : IRequestHandler<GetCounterpartyImportTemplateQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public Task<Result<DownloadableFile>> HandleAsync(GetCounterpartyImportTemplateQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var entity = CounterpartySheet.NameOf(CounterpartyKind.LegalEntity);
        CounterpartySheetRow[] sample =
        [
            new(0, entity, "Товариство з обмеженою відповідальністю «Приклад»", "ТОВ «Приклад»", "12345678", "м. Київ, вул. Зразкова, 1", "Петренко Іван Олегович", "Директор", "ivan.petrenko@example.com", "+380501234567"),
            new(0, entity, "Товариство з обмеженою відповідальністю «Приклад»", "ТОВ «Приклад»", "12345678", "м. Київ, вул. Зразкова, 1", "Коваль Олена Петрівна", "Головний бухгалтер", "olena.koval@example.com", null),
            new(0, CounterpartySheet.NameOf(CounterpartyKind.Entrepreneur), "Мельник Андрій Сергійович", "ФОП Мельник А. С.", "1234567899", "м. Львів", null, null, null, null),
        ];
        var instructions = new ReportFactList()
            .Add(Texts.T("Приклади"), Texts.T("Видаліть рядки з прикладами й заповніть таблицю своїми даними. Назви стовпців не змінюйте."))
            .Add(Texts.T("Обов'язкові стовпці"), Texts.T("«Вид» і «Назва»."))
            .Add(Texts.T("Стовпець «Вид»"), Texts.T("Впишіть «Юридична особа», «ФОП» або «Фізична особа»."))
            .Add(Texts.T("Стовпець «Код»"), Texts.T("Для юридичної особи — код ЄДРПОУ, для підприємця чи людини — РНОКПП."))
            .Add(Texts.T("Кілька контактних осіб"), Texts.T("Для кожної додайте окремий рядок і повторіть у ньому вид, назву й код контрагента."))
            .Items;
        return writer.WriteAsync(CounterpartyTable.Of(Texts.T("Шаблон імпорту контрагентів"), Array.ConvertAll(sample, CounterpartyTable.RowOf), instructions, isForImport: true), ReportFormat.Xlsx, "counterparties-import-template", cancellationToken);
    }
}
