using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Shared.Files;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Workbooks;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// Has the processing service read the uploaded tables (<c>Processing:Url</c>): a stranger's workbook is never opened in this
/// process then, and there is no way back to doing it here. A service that is not there is no fault of the file, which is
/// read later; one that goes down over a file twice is, and the file is refused, or every run of its import would take
/// the service down again.
/// </summary>
/// <param name="client">The client of the service.</param>
/// <param name="time">The clock of the pauses.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RemoteTableReader(ProcessingClient client, TimeProvider time, ILogger<RemoteTableReader> logger) : ITableReader
{
    /// <summary>
    /// How many times the service is asked again after it broke off, while it starts anew.
    /// </summary>
    private const int MaxReturns = 8;

    /// <summary>
    /// How long one exchange may take: the waiting for a turn there (15 s), the reading (20 s) and its last step, which
    /// nothing else bounds. Nobody waits for it but the background work.
    /// </summary>
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(90);

    /// <summary>
    /// The pause before the service is asked again.
    /// </summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public async Task<Result<UploadedTable>> ReadAsync(Stream content, long length, TableFormat format, int maxRows, int maxColumns, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (length is <= 0 or > ProcessingLimits.MaxTableBytes)
        {
            return TableErrors.Of(new TableOutcome(length <= 0 ? TableVerdict.Unreadable : TableVerdict.TooLarge), format, maxRows, maxColumns);
        }

        var start = content.Position;
        var answer = await SendAsync();
        if (answer.IsBroken)
        {
            LogBroken();
            for (var attempt = 0; attempt < MaxReturns && answer.Result is ProcessingResult.Unavailable or ProcessingResult.Busy; attempt++)
            {
                await Task.Delay(Pause, time, cancellationToken);
                answer = await SendAsync();
                if (answer.IsBroken)
                {
                    LogPoison();
                    return TableErrors.TooComplex();
                }
            }
        }

        switch (answer.Result)
        {
            case ProcessingResult.Done when TableFrame.Read(answer.Content, maxRows, maxColumns) is { } table && TableCheck.Passes(table, maxRows, maxColumns):
                return new UploadedTable(table.FirstRow, table.Rows);
            case ProcessingResult.Done:
                LogRefused();
                return ProcessingErrors.Unavailable();
            case ProcessingResult.Refused when TableRequest.RefusalOf(answer.Outcome) is { } verdict:
                return TableErrors.Of(new TableOutcome(verdict, Cell: TableCheck.IsCell(answer.Cell) ? answer.Cell : null), format, maxRows, maxColumns);
            case ProcessingResult.Busy:
                return TableErrors.Busy();
            default:
                return ProcessingErrors.Unavailable();
        }

        Task<ProcessingAnswer> SendAsync()
        {
            content.Position = start;
            List<KeyValuePair<string, string>> headers =
            [
                new(ProcessingHeaders.TableKind, TableRequest.NameOf(format == TableFormat.Csv ? TableKind.Csv : TableKind.Xlsx)),
                new(ProcessingHeaders.TableSize, TableRequest.Format(maxRows, maxColumns)),
            ];
            return client.SendAsync(ProcessingRoutes.Workbooks, content, length, TableFrame.MaxLength(maxRows, maxColumns), headers, TimeLimit, cancellationToken);
        }
    }

    /// <summary>
    /// Logs a service that broke off over a table.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The processing service broke off while it read a table; the table is sent once more")]
    private partial void LogBroken();

    /// <summary>
    /// Logs a table that broke the service twice.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Error, Message = "The processing service broke off over the same table twice; the table was refused")]
    private partial void LogPoison();

    /// <summary>
    /// Logs rows that may not be used: a service that sends them is broken or not in our hands any more.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The processing service answered a table with something that is not its rows within the limits; it was refused")]
    private partial void LogRefused();
}
