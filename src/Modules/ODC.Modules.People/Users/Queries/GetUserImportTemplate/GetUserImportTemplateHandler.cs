using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.GetUserImportTemplate;

/// <summary>
/// Writes the sample rows.
/// </summary>
/// <param name="writer">Writes the file.</param>
internal sealed class GetUserImportTemplateHandler(IReportWriter writer) : IRequestHandler<GetUserImportTemplateQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public Task<Result<DownloadableFile>> HandleAsync(GetUserImportTemplateQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        UserSheetRow[] sample =
        [
            new(0, "ivan.petrenko@example.com", "Петренко", "Іван", "Олегович", "+380501234567", "SALES", SystemRoles.HeadOfUnit, "Начальник відділу продажу", "активний"),
            new(0, "ivan.petrenko@example.com", "Петренко", "Іван", "Олегович", "+380501234567", "SALES", SystemRoles.Employee, "Менеджер з ключових клієнтів", "активний"),
            new(0, "olena.koval@example.com", "Коваль", "Олена", "Петрівна", null, "HR", SystemRoles.HrSpecialist, "Інспектор з кадрів", "активний"),
        ];
        var instructions = new ReportFactList()
            .Add(Texts.T("Приклади"), Texts.T("Видаліть рядки з прикладами й заповніть таблицю своїми даними. Назви стовпців не змінюйте."))
            .Add(Texts.T("Обов'язкові стовпці"), Texts.T("«Email», «Прізвище» та «Ім'я»."))
            .Add(Texts.T("Кілька посад"), Texts.T("Для кожної посади людини додайте окремий рядок з тією самою адресою. Перший рядок — основна посада."))
            .Add(Texts.T("Підрозділ і роль"), Texts.T("Впишіть коди зі сторінок «Структура» і «Ролі», а не назви."))
            .Add(Texts.T("Стовпець «Статус»"), Texts.T("«активний» або «заблокований». Порожня клітинка залишає обліковий запис таким, як він є, а новий створює активним."))
            .Add(Texts.T("Стовпець «РНОКПП»"), Texts.T("Порожній залишає номер, який уже є в кабінеті."))
            .Add(Texts.T("Порожні клітинки"), Texts.T("По батькові, телефон і посада, які вже є в кабінеті, лишаються. Щоб стерти таке значення, впишіть «-»."))
            .Items;
        var format = request.Format == SpreadsheetFormat.Csv ? ReportFormat.Csv : ReportFormat.Xlsx;
        return writer.WriteAsync(UserTable.Of(Texts.T("Шаблон імпорту користувачів"), Array.ConvertAll(sample, UserTable.RowOf), instructions, isForImport: true), format, "users-import-template", cancellationToken);
    }
}
