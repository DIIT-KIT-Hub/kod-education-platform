using System.Globalization;
using System.Text;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Display;
using Serilog.Formatting.Json;

namespace ODC.Web.Logging;

/// <summary>
/// Writes an event of the JSON file: one compact JSON object (CLEF) on a line of its own, with the template (<c>@mt</c>)
/// and the rendered text (<c>@m</c>) together — Serilog's own formatters write only one of the two, so either the search
/// in the texts or the grouping by the template would be lost. The text is the one the text file shows. The control
/// characters and the marks that turn the direction of the text are written as JSON escapes: a shipper gets the value as
/// it was, and whoever reads the file itself is not misled by it (audit WEB-03).
/// </summary>
internal sealed class CompactEventFormatter : ITextFormatter
{
    /// <summary>
    /// The longest rendered text of an event, in characters. The values it is made of stand beside it whole.
    /// </summary>
    internal const int MaxMessageLength = 16 * 1024;

    /// <summary>
    /// The largest buffer a thread keeps for its next event, in characters.
    /// </summary>
    private const int MaxKeptBuffer = 64 * 1024;

    /// <summary>
    /// Renders the text of an event as the text sinks do.
    /// </summary>
    private static readonly MessageTemplateTextFormatter Text = new("{Message:lj}", CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes the values of the properties.
    /// </summary>
    private static readonly JsonValueFormatter Values = new("$type");

    /// <summary>
    /// The buffer of the thread, while no event is being written with it.
    /// </summary>
    [ThreadStatic]
    private static StringBuilder? _kept;

    /// <inheritdoc />
    public void Format(LogEvent logEvent, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(output);
        var message = Render(logEvent);

        // The whole event first: a value that cannot be written leaves no half of a line in the file.
        var json = Rent();
        using (var writer = new StringWriter(json, CultureInfo.InvariantCulture))
        {
            Write(logEvent, message, writer);
        }

        foreach (var chunk in json.GetChunks())
        {
            WriteEscaped(chunk.Span, output);
        }

        output.WriteLine();
        Return(json);
    }

    /// <summary>
    /// The text of an event, cut to <see cref="MaxMessageLength"/>.
    /// </summary>
    /// <param name="logEvent">The event.</param>
    /// <returns>The text.</returns>
    private static string Render(LogEvent logEvent)
    {
        var text = Rent();
        using (var writer = new StringWriter(text, CultureInfo.InvariantCulture))
        {
            Text.Format(logEvent, writer);
        }

        string message;
        if (text.Length <= MaxMessageLength)
        {
            message = text.ToString();
        }
        else
        {
            // Never half of a surrogate pair.
            var length = char.IsHighSurrogate(text[MaxMessageLength - 1]) ? MaxMessageLength - 1 : MaxMessageLength;
            message = string.Concat(text.ToString(0, length), "…");
        }

        Return(text);
        return message;
    }

    /// <summary>
    /// Writes an event as a JSON object.
    /// </summary>
    /// <param name="logEvent">The event.</param>
    /// <param name="message">Its text.</param>
    /// <param name="json">The writer.</param>
    private static void Write(LogEvent logEvent, string message, StringWriter json)
    {
        json.Write("{\"@t\":\"");
        json.Write(logEvent.Timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        json.Write("\",\"@mt\":");
        JsonValueFormatter.WriteQuotedJsonString(logEvent.MessageTemplate.Text, json);
        json.Write(",\"@m\":");
        JsonValueFormatter.WriteQuotedJsonString(message, json);

        // CLEF: an event without a level is Information.
        if (logEvent.Level != LogEventLevel.Information)
        {
            json.Write(",\"@l\":\"");
            json.Write(logEvent.Level.ToString());
            json.Write('"');
        }

        if (logEvent.Exception is { } exception)
        {
            json.Write(",\"@x\":");
            JsonValueFormatter.WriteQuotedJsonString(exception.ToString(), json);
        }

        if (logEvent.TraceId is { } trace)
        {
            json.Write(",\"@tr\":\"");
            json.Write(trace.ToHexString());
            json.Write('"');
        }

        if (logEvent.SpanId is { } span)
        {
            json.Write(",\"@sp\":\"");
            json.Write(span.ToHexString());
            json.Write('"');
        }

        foreach (var (name, value) in logEvent.Properties)
        {
            json.Write(',');

            // CLEF keeps the names that begin with one "@" for itself.
            JsonValueFormatter.WriteQuotedJsonString(name.StartsWith('@') ? "@" + name : name, json);
            json.Write(':');
            Values.Format(value, json);
        }

        json.Write('}');
    }

    /// <summary>
    /// Writes JSON with escapes instead of the characters a log must not show as they are. They stand only inside its
    /// strings, where an escape means the same character.
    /// </summary>
    /// <param name="json">The JSON.</param>
    /// <param name="output">The writer.</param>
    private static void WriteEscaped(ReadOnlySpan<char> json, TextWriter output)
    {
        var rest = json;
        for (var at = rest.IndexOfAny(SingleLineSink.Unsafe); at >= 0; at = rest.IndexOfAny(SingleLineSink.Unsafe))
        {
            output.Write(rest[..at]);
            output.Write("\\u");
            output.Write(((int)rest[at]).ToString("x4", CultureInfo.InvariantCulture));
            rest = rest[(at + 1)..];
        }

        output.Write(rest);
    }

    /// <summary>
    /// Takes the buffer of the thread, or a new one while it is in use (a value that logs as it is written).
    /// </summary>
    /// <returns>An empty buffer.</returns>
    private static StringBuilder Rent()
    {
        var buffer = _kept ?? new StringBuilder(1024);
        _kept = null;
        return buffer.Clear();
    }

    /// <summary>
    /// Keeps a buffer for the next event of the thread, unless one large event made it large.
    /// </summary>
    /// <param name="buffer">The buffer.</param>
    private static void Return(StringBuilder buffer)
    {
        if (buffer.Capacity <= MaxKeptBuffer)
        {
            _kept = buffer;
        }
    }
}
