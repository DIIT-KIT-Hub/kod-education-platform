using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;

/// <summary>
/// Builds the file of what a list of resolutions shows the user, and audits the export with its filters (never the searched
/// text).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="register">Finds the resolutions.</param>
/// <param name="rows">Describes them.</param>
/// <param name="visibility">Whether the user is a guest, who exports nothing.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExportResolutionsHandler(
    OrganizationDbContext db,
    ResolutionRegister register,
    ResolutionRows rows,
    DocumentVisibility visibility,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<ExportResolutionsQuery, Result<DownloadableFile>>
{
    /// <summary>
    /// The most resolutions of one file.
    /// </summary>
    public const int MaxRows = 10_000;

    /// <summary>
    /// The error code of an export of more resolutions than a file takes.
    /// </summary>
    public const string TooLargeErrorCode = "export_too_large";

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportResolutionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (visibility.IsGuest)
        {
            return DocumentRegister.NotForGuests();
        }

        // One row more than the file takes tells that there are too many, without counting them all.
        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim();
        var found = await register.FindAsync(request.Scope, request.State, search, cancellationToken);
        var resolutions = await found.Take(MaxRows + 1).ToListAsync(cancellationToken);
        if (resolutions.Count > MaxRows)
        {
            return Error.Validation(Texts.T("Знайдено понад {0} доручень. Звузьте відбір, щоб експортувати їх частинами.", MaxRows), TooLargeErrorCode);
        }

        string[] headers =
        [
            Texts.T("Номер документа"),
            Texts.T("Документ"),
            Texts.T("Доручення"),
            Texts.T("Автор доручення"),
            Texts.T("Відповідальна людина"),
            Texts.T("Статус"),
            Texts.T("Строк виконання"),
            Texts.T("Виконано"),
            Texts.T("Вчасно"),
            Texts.T("На контролі"),
            Texts.T("Робочих днів до строку"),
            Texts.T("Робочих днів прострочення"),
            Texts.T("Підпис автора"),
        ];
        var items = await rows.DescribeAsync(resolutions, cancellationToken);
        var lines = items.Select(IReadOnlyList<string?> (r) =>
        [
            r.RegistrationNumber,
            r.DocumentTitle,
            r.Text,
            r.Author.FullName,
            r.Responsible.FullName,
            NameOf(r),
            DayOf(r.DueOn),
            DayOf(r.ExecutedOn),
            InTimeOf(r),
            YesOrNo(r.IsControlled),
            r.IsOverdue || r.IsLate ? null : r.WorkingDays?.ToString(CultureInfo.InvariantCulture),
            r.IsOverdue || r.IsLate ? r.WorkingDays?.ToString(CultureInfo.InvariantCulture) : null,
            SignatureOf(r),
        ]);
        var content = RegisterSheet.Write(request.Format, Texts.T("Доручення"), headers, lines);
        audit.Add(AuditActions.ResolutionsExported, details: Describe(request, search, items.Count));
        await db.SaveChangesAsync(cancellationToken);

        var name = string.Create(CultureInfo.InvariantCulture, $"resolutions-{TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone):yyyyMMdd-HHmm}");
        return request.Format == RegisterFormat.Csv
            ? new DownloadableFile(new MemoryStream(content), $"{name}.csv", "text/csv")
            : new DownloadableFile(new MemoryStream(content), $"{name}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    /// <summary>
    /// What the audit entry says of an export: how many resolutions, the format and the filters; that a text was searched
    /// for, never the text.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="search">The searched text.</param>
    /// <param name="count">How many resolutions the file has.</param>
    /// <returns>The details.</returns>
    private static string Describe(ExportResolutionsQuery request, string? search, int count)
    {
        List<string> parts = [string.Create(CultureInfo.InvariantCulture, $"доручень: {count}"), $"формат: {request.Format}", $"список: {request.Scope}"];
        if (request.State is { } state)
        {
            parts.Add($"стан: {state}");
        }

        if (search is not null)
        {
            parts.Add("з пошуком");
        }

        return string.Join("; ", parts);
    }

    /// <summary>
    /// Names the state of a resolution.
    /// </summary>
    /// <param name="item">The resolution.</param>
    /// <returns>The name.</returns>
    private static string NameOf(ResolutionListItemDto item) => item.State switch
    {
        ResolutionState.Done => Texts.In("resolution", "Виконано"),
        ResolutionState.Cancelled => Texts.In("resolution", "Скасовано"),
        ResolutionState.Draft => Texts.In("resolution", "Чекає на підпис"),
        _ when item.IsOverdue => Texts.In("resolution", "Прострочено"),
        _ when item.HasReports => Texts.In("resolution", "Є звіт"),
        _ => Texts.In("resolution", "На виконанні"),
    };

    /// <summary>
    /// Tells whether a resolution was executed in time.
    /// </summary>
    /// <param name="item">The resolution.</param>
    /// <returns>Yes or no; nothing until it is executed.</returns>
    private static string? InTimeOf(ResolutionListItemDto item) => item.ExecutedOn is null ? null : YesOrNo(!item.IsLate);

    /// <summary>
    /// Tells whether the author signed a resolution.
    /// </summary>
    /// <param name="item">The resolution.</param>
    /// <returns>The words.</returns>
    private static string SignatureOf(ResolutionListItemDto item)
    {
        if (!item.IsSigned)
        {
            return Texts.In("resolution", "Без підпису");
        }

        return item.IsChangedAfterSigning ? Texts.In("resolution", "Змінено після підпису") : Texts.In("resolution", "Підписано");
    }

    /// <summary>
    /// Writes a flag.
    /// </summary>
    /// <param name="value">The flag.</param>
    /// <returns>Yes or no.</returns>
    private static string YesOrNo(bool value) => value ? Texts.T("Так") : Texts.T("Ні");

    /// <summary>
    /// Writes a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The day, or nothing.</returns>
    private static string? DayOf(DateOnly? day) => day?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
