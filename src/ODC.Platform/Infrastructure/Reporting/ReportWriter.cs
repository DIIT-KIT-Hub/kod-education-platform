using System.Diagnostics;
using System.Globalization;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The report service: names the organization of the unit of work, the person and the moment, takes a turn of the lane and has
/// the file written in the format asked for.
/// </summary>
/// <param name="lane">The lane of this process.</param>
/// <param name="organization">The organization of the unit of work.</param>
/// <param name="currentUser">Who asks for the file.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="metrics">Counts the files.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ReportWriter(
    ReportLane lane,
    OrganizationContext organization,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    OdcMetrics metrics,
    ILogger<ReportWriter> logger) : IReportWriter
{
    /// <summary>
    /// The error code of a server that writes as many files as it may.
    /// </summary>
    internal const string BusyCode = "report_busy";

    /// <inheritdoc />
    public Task<Result<DownloadableFile>> WriteAsync(ReportTable table, ReportFormat format, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentException.ThrowIfNullOrEmpty(name);
        var origin = Origin();

        // A template is the same whenever it is taken; a list is as it was at its moment.
        var file = table.IsForImport
            ? name
            : string.Create(CultureInfo.InvariantCulture, $"{name}-{TimeZoneInfo.ConvertTime(origin.Moment, KyivTime.Zone):yyyyMMdd-HHmm}");
        return format switch
        {
            ReportFormat.Xlsx => MakeAsync(format, $"{file}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", table.Rows.Count, output => ReportWorkbook.Write(output, table, origin, cancellationToken), cancellationToken),
            ReportFormat.Csv => MakeAsync(format, $"{file}.csv", "text/csv; charset=utf-8", table.Rows.Count, output => ReportCsv.Write(output, table, cancellationToken), cancellationToken),
            ReportFormat.Pdf => MakeAsync(format, $"{file}.pdf", "application/pdf", table.Rows.Count, output => ReportPdf.Write(output, table, origin, cancellationToken), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "There is no such format."),
        };
    }

    /// <inheritdoc />
    public Task<Result<DownloadableFile>> WriteAsync(ReportPaper paper, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paper);
        ArgumentException.ThrowIfNullOrEmpty(name);
        var origin = Origin();
        return MakeAsync(ReportFormat.Pdf, $"{name}.pdf", "application/pdf", paper.Blocks.Count, output => ReportPdf.Write(output, paper, origin, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// The refusal of a PDF of more pages than anybody prints.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error TooLong()
        => Error.Validation(Texts.T("Файл PDF мав би понад {0} сторінок. Оберіть Excel або звузьте відбір.", ReportPages.MaxPages), ReportLimits.TooLargeCode);

    /// <summary>
    /// The refusal of a server busy with other files.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Busy()
        => new(BusyCode, Texts.T("Сервер зараз формує інші файли. Спробуйте ще раз за кілька секунд."), ErrorType.Unavailable) { RetryAfter = TimeSpan.FromSeconds(10) };

    /// <summary>
    /// Where the file comes from.
    /// </summary>
    /// <returns>The organization, the person and the moment.</returns>
    private ReportOrigin Origin() => new(organization.Current?.Name, currentUser.DisplayName, timeProvider.GetUtcNow());

    /// <summary>
    /// Makes a file in a turn of the lane.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="contentType">Its media type.</param>
    /// <param name="count">How many rows or parts it has.</param>
    /// <param name="write">Writes it.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The file or the refusal.</returns>
    private async Task<Result<DownloadableFile>> MakeAsync(ReportFormat format, string fileName, string contentType, int count, Action<Stream> write, CancellationToken cancellationToken)
    {
        var kind = format.ToString().ToLowerInvariant();
        using var turn = await lane.EnterAsync(cancellationToken);
        if (turn is null)
        {
            metrics.RecordReport(kind, "busy");
            return Busy();
        }

        var content = new MemoryStream();
        var started = Stopwatch.GetTimestamp();
        try
        {
            write(content);
        }
        catch (ReportTooLongException)
        {
            await content.DisposeAsync();
            metrics.RecordReport(kind, "too_large");
            return TooLong();
        }
        catch
        {
            await content.DisposeAsync();
            throw;
        }

        content.Position = 0;
        metrics.RecordReport(kind, "written");
        var duration = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        LogWritten(kind, count, content.Length, duration);
        return new DownloadableFile(content, fileName, contentType);
    }

    /// <summary>
    /// Logs a file; never its name, its title or whose it is.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="count">How many rows or parts it has.</param>
    /// <param name="size">Its size in bytes.</param>
    /// <param name="elapsed">How long the writing took, in milliseconds.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "A report was written as {Format}: {Count} rows or parts, {Size} bytes in {Elapsed} ms")]
    private partial void LogWritten(string format, int count, long size, long elapsed);
}
