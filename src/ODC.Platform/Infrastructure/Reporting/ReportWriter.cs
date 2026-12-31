using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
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
/// the file written in the format asked for. A long export takes no turn: one is made at a time anyway, and it would keep the
/// place of the short ones for minutes.
/// </summary>
/// <param name="lane">The lane of this process.</param>
/// <param name="organization">The organization of the unit of work.</param>
/// <param name="currentUser">Who asks for the file.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="spools">Keeps on the disk what is too large for the memory.</param>
/// <param name="divided">How a long list is divided.</param>
/// <param name="limits">The lane of the unit of work.</param>
/// <param name="metrics">Counts the files.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ReportWriter(
    ReportLane lane,
    OrganizationContext organization,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ReportSpools spools,
    ReportFileLimits divided,
    ReportLimits limits,
    OdcMetrics metrics,
    ILogger<ReportWriter> logger) : IReportWriter
{
    /// <summary>
    /// The error code of a server that writes as many files as it may.
    /// </summary>
    internal const string BusyCode = "report_busy";

    /// <inheritdoc />
    public ReportRows NewRows() => new(spools.New);

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> PackAsync(string fileName, Func<Stream, CancellationToken, Task<Error?>> write, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(write);
        var content = new ReportContent(spools.New);
        try
        {
            if (await write(content, cancellationToken) is { } refused)
            {
                await content.DisposeAsync();
                return refused;
            }

            content.Complete();
        }
        catch
        {
            await content.DisposeAsync();
            throw;
        }

        return new DownloadableFile(content, fileName, "application/zip");
    }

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
        var (extension, mediaType) = format switch
        {
            ReportFormat.Xlsx => ("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            ReportFormat.Csv => ("csv", "text/csv; charset=utf-8"),
            ReportFormat.Pdf => ("pdf", "application/pdf"),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "There is no such format."),
        };
        var parts = RowRange.Divide(table.Rows, divided.RowsOf(format));
        return parts.Count == 1
            ? MakeAsync(format, $"{file}.{extension}", mediaType, table.Rows.Count, output => Write(output, table, format, Choose(), origin, cancellationToken), cancellationToken)
            : MakeAsync(format, $"{file}.zip", "application/zip", table.Rows.Count, WriteArchive, cancellationToken);

        ReportColumnChoice? Choose() => format == ReportFormat.Pdf ? ReportPdf.Choose(table, cancellationToken) : null;

        void WriteArchive(Stream output)
        {
            var choice = Choose();
            using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
            for (var i = 0; i < parts.Count; i++)
            {
                // The files are compressed already, a CSV is never divided.
                var entry = archive.CreateEntry(string.Create(CultureInfo.InvariantCulture, $"{file}-{i + 1}.{extension}"), CompressionLevel.NoCompression);
                entry.LastWriteTime = TimeZoneInfo.ConvertTime(origin.Moment, KyivTime.Zone);
                using var content = entry.Open();
                var part = table with { Title = Texts.T("{0}, частина {1} з {2}", table.Title, i + 1, parts.Count), Rows = parts[i] };
                Write(content, part, format, choice, origin, cancellationToken);
            }
        }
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
    /// The refusal of a server busy with other files.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Busy()
        => new(BusyCode, Texts.T("Сервер зараз формує інші файли. Спробуйте ще раз за кілька секунд."), ErrorType.Unavailable) { RetryAfter = TimeSpan.FromSeconds(10) };

    /// <summary>
    /// Writes one file of a list.
    /// </summary>
    /// <param name="output">Where it goes.</param>
    /// <param name="table">The list, or its part.</param>
    /// <param name="format">The format.</param>
    /// <param name="choice">The columns of a PDF.</param>
    /// <param name="origin">Where the file comes from.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    private void Write(Stream output, ReportTable table, ReportFormat format, ReportColumnChoice? choice, ReportOrigin origin, CancellationToken cancellationToken)
    {
        switch (format)
        {
            case ReportFormat.Xlsx:
                ReportWorkbook.Write(output, table, origin, divided.SheetRows, cancellationToken);
                break;
            case ReportFormat.Csv:
                ReportCsv.Write(output, table, cancellationToken);
                break;
            default:
                ReportPdf.Write(output, table, choice ?? ReportPdf.Choose(table, cancellationToken), origin, cancellationToken);
                break;
        }
    }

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
        using var turn = limits.IsLarge ? null : await lane.EnterAsync(cancellationToken);
        if (turn is null && !limits.IsLarge)
        {
            metrics.RecordReport(kind, "busy");
            return Busy();
        }

        var content = new ReportContent(spools.New);
        var started = Stopwatch.GetTimestamp();
        try
        {
            write(content);
            content.Complete();
        }
        catch
        {
            await content.DisposeAsync();
            throw;
        }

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
