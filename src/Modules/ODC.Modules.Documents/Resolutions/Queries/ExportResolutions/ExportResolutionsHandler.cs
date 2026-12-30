using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;

/// <summary>
/// Builds the file of what a list of resolutions shows the user, and audits the export with its filters (never the searched
/// text).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="register">Finds the resolutions.</param>
/// <param name="descriptions">Describes them.</param>
/// <param name="visibility">Whether the user is a guest, who exports nothing.</param>
/// <param name="exports">Reads the list part by part and makes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportResolutionsHandler(
    OrganizationDbContext db,
    ResolutionRegister register,
    ResolutionRows descriptions,
    DocumentVisibility visibility,
    ReportExports exports,
    IAuditLogger audit) : IRequestHandler<ExportResolutionsQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportResolutionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (visibility.IsGuest)
        {
            return DocumentRegister.NotForGuests();
        }

        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim();

        return await exports.MakeAsync(
            db,
            request.Format,
            "resolutions",
            (rows, token) => ReadAsync(request, search, rows, token),
            count => audit.Add(AuditActions.ResolutionsExported, details: Describe(request, search, count)),
            cancellationToken);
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
    /// The name of a list of resolutions.
    /// </summary>
    /// <param name="scope">The list.</param>
    /// <returns>The name.</returns>
    private static string NameOf(ResolutionListScope scope) => scope switch
    {
        ResolutionListScope.Issued => Texts.In("resolution-list", "Видані мною"),
        ResolutionListScope.Controlled => Texts.In("resolution-list", "На контролі"),
        _ => Texts.In("resolution-list", "Мої доручення"),
    };

    /// <summary>
    /// The name of a state filter.
    /// </summary>
    /// <param name="state">The filter.</param>
    /// <returns>The name.</returns>
    private static string NameOf(ResolutionListState state) => state switch
    {
        ResolutionListState.Reported => Texts.In("resolution-list", "Звіт на розгляді"),
        ResolutionListState.Overdue => Texts.In("resolution-list", "Прострочені"),
        ResolutionListState.Soon => Texts.In("resolution-list", "Строк невдовзі"),
        ResolutionListState.Done => Texts.In("resolution-list", "Виконані"),
        ResolutionListState.Draft => Texts.In("resolution-list", "Чекають на підпис"),
        _ => Texts.In("resolution-list", "Чекають на звіт"),
    };

    /// <summary>
    /// Reads the resolutions of the file.
    /// </summary>
    /// <param name="request">The filters.</param>
    /// <param name="search">The searched text.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The table, or why there is none.</returns>
    private async Task<Result<ReportTable>> ReadAsync(ExportResolutionsQuery request, string? search, ReportRows rows, CancellationToken cancellationToken)
    {
        var found = await register.FindAsync(request.Scope, request.State, search, cancellationToken);
        var tooLong = await exports.ReadInPartsAsync(found.Select(static r => r.Id), request.Format, (part, token) => AddAsync(part, rows, token), cancellationToken);
        if (tooLong is not null)
        {
            return tooLong;
        }

        ReportColumn[] columns =
        [
            new(Texts.T("Номер документа"), ReportColumnKind.Code),
            new(Texts.T("Документ"), Weight: 1.5),
            new(Texts.T("Доручення"), Weight: 2),
            new(Texts.T("Автор доручення")),
            new(Texts.T("Відповідальна людина")),
            new(Texts.T("Статус")),
            new(Texts.T("Строк виконання"), ReportColumnKind.Day),
            new(Texts.T("Виконано"), ReportColumnKind.Day),
            new(Texts.T("Вчасно"), IsDetail: true),
            new(Texts.T("На контролі"), IsDetail: true),
            new(Texts.T("Робочих днів до строку"), ReportColumnKind.Number, IsDetail: true),
            new(Texts.T("Робочих днів прострочення"), ReportColumnKind.Number, IsDetail: true),
            new(Texts.T("Підпис автора"), IsDetail: true),
        ];
        var facts = new ReportFactList()
            .Add(Texts.T("Розділ"), NameOf(request.Scope))
            .Add(Texts.T("Статус"), request.State is { } state ? NameOf(state) : null)
            .AddSearch(search)
            .Items;
        return new ReportTable(Texts.T("Доручення"), columns, rows, facts);
    }

    /// <summary>
    /// Adds the rows of some resolutions in their order.
    /// </summary>
    /// <param name="ids">The resolutions.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AddAsync(Guid[] ids, ReportRows rows, CancellationToken cancellationToken)
    {
        var resolutions = await db.Resolutions.AsNoTracking().Where(r => ids.Contains(r.Id)).ToDictionaryAsync(static r => r.Id, cancellationToken);
        foreach (var item in await descriptions.DescribeAsync([.. ids.Select(id => resolutions[id])], cancellationToken))
        {
            var isLate = item.IsOverdue || item.IsLate;
            rows.Add([
                item.RegistrationNumber,
                item.DocumentTitle,
                item.Text,
                item.Author.FullName,
                item.Responsible.FullName,
                NameOf(item),
                item.DueOn,
                item.ExecutedOn,
                InTimeOf(item),
                YesOrNo(item.IsControlled),
                isLate ? null : item.WorkingDays,
                isLate ? item.WorkingDays : null,
                SignatureOf(item),
            ]);
        }
    }
}
