using System.Globalization;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Json;

namespace ODC.Processing.Logging;

/// <summary>
/// Writes an event as one line of compact JSON (CLEF) with both the template (<c>@mt</c>) and the finished text
/// (<c>@m</c>), as the cabinet's own JSON log does: the one groups, the other reads. The trace is that of the cabinet's
/// request, when it named one.
/// </summary>
internal sealed class ClefFormatter : ITextFormatter
{
    /// <summary>
    /// The property a request's trace is kept under until it is written as <c>@tr</c>.
    /// </summary>
    public const string TraceProperty = "TraceId";

    /// <summary>
    /// Writes the values.
    /// </summary>
    private readonly JsonValueFormatter _values = new(typeTagName: "$type");

    /// <inheritdoc />
    public void Format(LogEvent logEvent, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(output);
        output.Write("{\"@t\":\"");
        output.Write(logEvent.Timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        output.Write("\",\"@mt\":");
        JsonValueFormatter.WriteQuotedJsonString(logEvent.MessageTemplate.Text, output);
        output.Write(",\"@m\":");
        JsonValueFormatter.WriteQuotedJsonString(logEvent.RenderMessage(CultureInfo.InvariantCulture), output);
        if (logEvent.Level != LogEventLevel.Information)
        {
            output.Write(",\"@l\":\"");
            output.Write(logEvent.Level);
            output.Write('"');
        }

        if (logEvent.Exception is { } exception)
        {
            output.Write(",\"@x\":");
            JsonValueFormatter.WriteQuotedJsonString(exception.ToString(), output);
        }

        if (logEvent.Properties.TryGetValue(TraceProperty, out var trace) && trace is ScalarValue { Value: string text })
        {
            output.Write(",\"@tr\":");
            JsonValueFormatter.WriteQuotedJsonString(text, output);
        }

        foreach (var (name, value) in logEvent.Properties.Where(static p => p.Key != TraceProperty))
        {
            output.Write(',');

            // A name that begins with the sign of the format's own fields is written with two of them.
            JsonValueFormatter.WriteQuotedJsonString(name.StartsWith('@') ? "@" + name : name, output);
            output.Write(':');
            _values.Format(value, output);
        }

        output.WriteLine('}');
    }
}
