using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Events;

namespace ODC.Web.Logging;

/// <summary>
/// Keeps an event of the text sinks (the console and the text file) on one line of its own (audit WEB-03, CWE-117): the
/// values of an event may hold what an anonymous request sent — its path, its user agent — and the text template writes
/// them as they are, so a decoded <c>%0A</c> began a second line that looked like a genuine entry. The control characters,
/// the line separators and the characters that turn the direction of the text are written as visible escapes
/// (<c>\n</c>, <c>\u001b</c>), and every line of an exception after its place in the event is indented, so none of them can
/// pass for an entry. The JSON file, the table and the collector get the values as they are: their formats escape them.
/// </summary>
/// <param name="inner">The sink that writes the text.</param>
internal sealed class SingleLineSink(ILogEventSink inner) : ILogEventSink, IDisposable
{
    /// <summary>
    /// The characters a value must not write as they are: the C0 and C1 controls, the line and the paragraph separator and
    /// the marks that change the direction of the text after them.
    /// </summary>
    internal static readonly SearchValues<char> Unsafe = SearchValues.Create(
    [
        .. Enumerable.Range(0, 0x20).Select(static c => (char)c),
        .. Enumerable.Range(0x7F, 0x21).Select(static c => (char)c),
        '\u2028', '\u2029', '\u200E', '\u200F',
        .. Enumerable.Range(0x202A, 5).Select(static c => (char)c),
        .. Enumerable.Range(0x2066, 4).Select(static c => (char)c),
    ]);

    /// <summary>
    /// What the lines of an exception begin with: an entry begins with its date.
    /// </summary>
    private const string ExceptionIndent = "    ";

    /// <summary>
    /// Adds text sinks whose events stay on lines of their own.
    /// </summary>
    /// <param name="writeTo">The sinks of the logger.</param>
    /// <param name="configure">Adds the text sinks.</param>
    /// <returns>The configuration of the logger.</returns>
    public static LoggerConfiguration Add(LoggerSinkConfiguration writeTo, Action<LoggerSinkConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(writeTo);
        return writeTo.Sink(LoggerSinkConfiguration.Wrap(static sink => new SingleLineSink(sink), configure));
    }

    /// <inheritdoc />
    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        inner.Emit(Escaped(logEvent));
    }

    /// <inheritdoc />
    public void Dispose() => (inner as IDisposable)?.Dispose();

    /// <summary>
    /// The event with visible escapes instead of the unsafe characters; the event itself when it holds none.
    /// </summary>
    /// <param name="logEvent">The event.</param>
    /// <returns>The event to write.</returns>
    private static LogEvent Escaped(LogEvent logEvent)
    {
        List<LogEventProperty>? properties = null;
        foreach (var (name, value) in logEvent.Properties)
        {
            if (TryEscape(value, out var escaped))
            {
                properties ??= [.. logEvent.Properties.Select(static p => new LogEventProperty(p.Key, p.Value))];
                properties[properties.FindIndex(p => string.Equals(p.Name, name, StringComparison.Ordinal))] = new LogEventProperty(name, escaped);
            }
        }

        if (properties is null && logEvent.Exception is null)
        {
            return logEvent;
        }

        return new LogEvent(
            logEvent.Timestamp,
            logEvent.Level,
            logEvent.Exception is { } exception ? new IndentedException(exception) : null,
            logEvent.MessageTemplate,
            properties ?? logEvent.Properties.Select(static p => new LogEventProperty(p.Key, p.Value)),
            logEvent.TraceId ?? default,
            logEvent.SpanId ?? default);
    }

    /// <summary>
    /// Escapes the texts of a value at any depth.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="escaped">The value with escapes, when it needed any.</param>
    /// <returns><see langword="true"/> when the value held an unsafe character.</returns>
    private static bool TryEscape(LogEventPropertyValue value, [NotNullWhen(true)] out LogEventPropertyValue? escaped)
    {
        escaped = value switch
        {
            // Numbers, moments and identifiers write no text of anybody; any other object writes its ToString().
            ScalarValue { Value: null or bool or byte or short or int or long or double or decimal or Guid or DateTime or DateTimeOffset or TimeSpan or Enum } => null,
            ScalarValue { Value: { } scalar } => Escape(scalar as string ?? Convert.ToString(scalar, CultureInfo.InvariantCulture) ?? string.Empty) is { } text ? new ScalarValue(text) : null,
            SequenceValue sequence when sequence.Elements.Any(static e => TryEscape(e, out _)) => new SequenceValue(sequence.Elements.Select(EscapedOrSame)),
            StructureValue structure when structure.Properties.Any(static p => TryEscape(p.Value, out _)) => new StructureValue(
                structure.Properties.Select(static p => new LogEventProperty(p.Name, EscapedOrSame(p.Value))),
                structure.TypeTag),
            DictionaryValue dictionary when dictionary.Elements.Any(static e => TryEscape(e.Key, out _) || TryEscape(e.Value, out _)) => new DictionaryValue(
                dictionary.Elements.Select(static e => KeyValuePair.Create((ScalarValue)EscapedOrSame(e.Key), EscapedOrSame(e.Value)))),
            _ => null,
        };
        return escaped is not null;
    }

    /// <summary>
    /// The value with escapes, or the value itself when it needs none.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value to write.</returns>
    private static LogEventPropertyValue EscapedOrSame(LogEventPropertyValue value) => TryEscape(value, out var escaped) ? escaped : value;

    /// <summary>
    /// Escapes the unsafe characters of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with escapes, or <see langword="null"/> when it needs none.</returns>
    private static string? Escape(string text)
    {
        if (!text.AsSpan().ContainsAny(Unsafe))
        {
            return null;
        }

        var result = new StringBuilder(text.Length + 16);
        foreach (var character in text)
        {
            _ = character switch
            {
                '\r' => result.Append("\\r"),
                '\n' => result.Append("\\n"),
                '\t' => result.Append("\\t"),
                _ when Unsafe.Contains(character) => result.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture)),
                _ => result.Append(character),
            };
        }

        return result.ToString();
    }

    /// <summary>
    /// An exception as the text sinks write it: its whole text with every line indented and the other unsafe characters
    /// escaped (its message may repeat what a request sent).
    /// </summary>
    /// <param name="exception">The exception of the event.</param>
    private sealed class IndentedException(Exception exception) : Exception(exception.Message)
    {
        /// <inheritdoc />
        public override string ToString()
            => string.Join(
                Environment.NewLine,
                exception.ToString().ReplaceLineEndings("\n").Split('\n').Select(static line => ExceptionIndent + (Escape(line) ?? line)));
    }
}
