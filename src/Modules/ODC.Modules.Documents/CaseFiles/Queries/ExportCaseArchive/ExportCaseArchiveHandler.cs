using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.ExportCaseArchive;

/// <summary>
/// Checks that the user may have every document of the case, writes the package and records it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="archive">Writes the package.</param>
/// <param name="limits">The lane of the unit of work.</param>
/// <param name="writer">Keeps the package while it is made.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ExportCaseArchiveHandler(
    OrganizationDbContext db,
    CaseFileDesk desk,
    CaseArchive archive,
    ReportLimits limits,
    IReportWriter writer,
    ILogger<ExportCaseArchiveHandler> logger) : IRequestHandler<ExportCaseArchiveQuery, Result<DownloadableFile>>
{
    /// <summary>
    /// The error code of a case with a stored file that is not the registered one.
    /// </summary>
    public const string DamagedCode = "casefile_damaged";

    /// <summary>
    /// How large the documents of a case made in the quick lane are together.
    /// </summary>
    private const long QuickSize = 64L * 1024 * 1024;

    /// <summary>
    /// How many documents a case made in the quick lane has.
    /// </summary>
    private const int QuickDocuments = 100;

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportCaseArchiveQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await archive.FindAllowedAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var caseFile = found.Value;
        var documents = db.Documents.AsNoTracking().Where(d => d.CaseFileId == request.Id);
        if (!limits.IsLarge
            && (await documents.CountAsync(cancellationToken) > QuickDocuments || await documents.SumAsync(static d => d.File.Size, cancellationToken) > QuickSize))
        {
            return ReportLimits.TooLarge();
        }

        DownloadableFile file;
        try
        {
            var packed = await writer.PackAsync(CaseArchive.NameOf(caseFile), (output, ct) => archive.WriteAsync(request.Id, output, ct), cancellationToken);
            if (!packed.IsSuccess)
            {
                return packed.Error;
            }

            file = packed.Value;
        }
        catch (InvalidDataException exception)
        {
            LogDamaged(logger, exception, request.Id);
            return new Error(DamagedCode, Texts.T("Один із файлів справи пошкоджено, тому архівний пакет не зроблено. Зверніться до адміністратора кабінету."), ErrorType.Conflict);
        }

        try
        {
            desk.Record(AuditActions.CaseFileArchiveDownloaded, caseFile);
            await db.SaveChangesAsync(cancellationToken);
            return file;
        }
        catch
        {
            await file.Content.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Logs a case whose package cannot be made.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">What is wrong with the file.</param>
    /// <param name="caseFileId">The case.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The archive package of the case {CaseFileId} was not made: a stored file is damaged")]
    private static partial void LogDamaged(ILogger logger, Exception exception, Guid caseFileId);
}
