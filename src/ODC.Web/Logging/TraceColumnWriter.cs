using NpgsqlTypes;
using Serilog.Events;
using Serilog.Sinks.PostgreSQL.ColumnWriters;

namespace ODC.Web.Logging;

/// <summary>
/// Writes the trace or the span identifier of an event (W3C, lower-case hexadecimal) into a column of the log table,
/// so the rows of one request are found by the <c>traceId</c> of its error answer or audit entry with an index.
/// </summary>
/// <param name="span">Whether the column holds the span's identifier (else the trace's).</param>
internal sealed class TraceColumnWriter(bool span) : ColumnWriterBase(NpgsqlDbType.Varchar)
{
    /// <inheritdoc />
    public override object? GetValue(LogEvent logEvent, IFormatProvider? formatProvider = null)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        return span ? logEvent.SpanId?.ToHexString() : logEvent.TraceId?.ToHexString();
    }
}
