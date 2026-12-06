using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.GetUserImportTemplate;

/// <summary>
/// Writes the sample rows.
/// </summary>
/// <param name="spreadsheet">Writes the file.</param>
internal sealed class GetUserImportTemplateHandler(IUserSpreadsheet spreadsheet) : IRequestHandler<GetUserImportTemplateQuery, Result<DownloadableFile>>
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

        return Task.FromResult<Result<DownloadableFile>>(UserDirectory.ToFile(spreadsheet.Write(sample, request.Format), "users-import-template", request.Format));
    }
}
