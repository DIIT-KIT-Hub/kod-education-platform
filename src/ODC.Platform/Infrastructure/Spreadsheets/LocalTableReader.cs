using ODC.Processing.Core.Workbooks;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// Reads uploaded tables in this process, for a cabinet without a processing service: few at once (<see cref="SpreadsheetLane"/>).
/// </summary>
/// <param name="lane">The places of this process.</param>
internal sealed class LocalTableReader(SpreadsheetLane lane) : ITableReader
{
    /// <inheritdoc />
    public async Task<Result<UploadedTable>> ReadAsync(Stream content, long length, TableFormat format, int maxRows, int maxColumns, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var kind = format == TableFormat.Csv ? TableKind.Csv : TableKind.Xlsx;
        var (entered, outcome) = await lane.RunAsync(() => TableReader.Read(content, kind, maxRows, maxColumns), cancellationToken);
        if (!entered || outcome is null)
        {
            return TableErrors.Busy();
        }

        return outcome is { Verdict: TableVerdict.Read, Table: { } table }
            ? new UploadedTable(table.FirstRow, table.Rows)
            : TableErrors.Of(outcome, format, maxRows, maxColumns);
    }
}
