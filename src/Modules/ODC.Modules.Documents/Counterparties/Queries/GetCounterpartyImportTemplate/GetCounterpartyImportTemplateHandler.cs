using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.GetCounterpartyImportTemplate;

/// <summary>
/// Writes the sample rows: a legal entity with two contacts and an entrepreneur (made up, their codes only pass the check).
/// </summary>
internal sealed class GetCounterpartyImportTemplateHandler : IRequestHandler<GetCounterpartyImportTemplateQuery, Result<DownloadableFile>>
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
        var content = CounterpartySheet.Write(RegisterFormat.Xlsx, sample);
        return Task.FromResult<Result<DownloadableFile>>(new DownloadableFile(new MemoryStream(content), "counterparties-import-template.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
    }
}
