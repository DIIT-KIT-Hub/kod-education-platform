using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ODC.Web.Logging;
using Serilog.Events;
using Serilog.Parsing;

namespace ODC.Web.UnitTests.Logging;

/// <summary>
/// The JSON file of the log, which a shipper reads: the text and the template together, the trace, the name of the
/// process, and nothing of a request that could pass for an entry of its own (audit WEB-03).
/// </summary>
public sealed class CompactEventFormatterTests
{
    /// <summary>
    /// The moment of the events.
    /// </summary>
    private static readonly DateTimeOffset Moment = new(2026, 12, 25, 12, 30, 0, TimeSpan.FromHours(2));

    [Fact]
    public void An_event_carries_its_text_beside_its_template()
    {
        var json = Parse(Format(Event(LogEventLevel.Warning, "HTTP {RequestMethod} took {Elapsed:0.0} ms", null, ("RequestMethod", "GET"), ("Elapsed", 12.345))));

        Assert.Equal("HTTP {RequestMethod} took {Elapsed:0.0} ms", Text(json, "@mt"));
        Assert.Equal("HTTP GET took 12.3 ms", Text(json, "@m"));
        Assert.Equal("2026-12-25T10:30:00.0000000Z", Text(json, "@t"));
        Assert.Equal("Warning", Text(json, "@l"));
        Assert.Equal("GET", Text(json, "RequestMethod"));
        Assert.Equal(12.345, json.GetProperty("Elapsed").GetDouble());
    }

    [Fact]
    public void An_information_event_names_no_level_and_an_absent_part_is_left_out()
    {
        var json = Parse(Format(Event(LogEventLevel.Information, "Started", null)));

        Assert.All(["@l", "@x", "@tr", "@sp"], name => Assert.False(json.TryGetProperty(name, out _), name));
    }

    [Fact]
    public void An_event_carries_the_trace_and_the_span_of_its_request()
    {
        var trace = ActivityTraceId.CreateRandom();
        var span = ActivitySpanId.CreateRandom();
        var json = Parse(Format(new LogEvent(Moment, LogEventLevel.Error, null, new MessageTemplateParser().Parse("Failed"), [], trace, span)));

        Assert.Equal(trace.ToHexString(), Text(json, "@tr"));
        Assert.Equal(span.ToHexString(), Text(json, "@sp"));
    }

    [Fact]
    public void An_exception_stays_on_the_line_of_its_event()
    {
        var line = Format(Event(LogEventLevel.Error, "It failed", new InvalidOperationException("first\n{\"@m\":\"forged\"}")));

        Assert.Equal(1, line.Count(static c => c == '\n'));
        Assert.Contains("first\n{\"@m\":\"forged\"}", Text(Parse(line), "@x"), StringComparison.Ordinal);
    }

    [Fact]
    public void Control_characters_and_marks_of_direction_are_written_as_escapes_and_read_back_whole()
    {
        const string Hostile = "/x\r\n\u001b[31m\u0085\u2028\u202Egnp.exe\u2066\u007F\"\\";
        var line = Format(Event(LogEventLevel.Information, "GET {RequestPath}", null, ("RequestPath", Hostile)));

        var content = line.TrimEnd('\r', '\n');
        Assert.DoesNotContain(content, static c => char.IsControl(c) || c is '\u2028' or '\u202E' or '\u2066');
        Assert.Contains("\\u202e", content, StringComparison.Ordinal);
        Assert.Equal(Hostile, Text(Parse(line), "RequestPath"));
        Assert.Equal("GET " + Hostile, Text(Parse(line), "@m"));
    }

    [Fact]
    public void A_property_cannot_take_the_place_of_a_part_of_the_event()
    {
        var json = Parse(Format(Event(LogEventLevel.Information, "Text", null, ("@m", "forged"))));

        Assert.Equal("Text", Text(json, "@m"));
        Assert.Equal("forged", Text(json, "@@m"));
    }

    [Fact]
    public void The_text_of_a_huge_value_is_cut_while_the_value_stays_whole()
    {
        // The cut falls into the middle of a surrogate pair.
        var huge = new string('x', CompactEventFormatter.MaxMessageLength - 1) + string.Concat(Enumerable.Repeat("😀", 50_000));
        var json = Parse(Format(Event(LogEventLevel.Information, "{Filler}", null, ("Filler", huge))));

        Assert.Equal(huge[..(CompactEventFormatter.MaxMessageLength - 1)] + "…", Text(json, "@m"));
        Assert.Equal(huge, Text(json, "Filler"));
    }

    [Theory]
    [InlineData(null, "all")]
    [InlineData("All", "all")]
    [InlineData("web", "web")]
    [InlineData("Worker", "worker")]
    [InlineData("auth", "auth")]
    [InlineData("nonsense", "all")]
    public void The_name_of_the_process_follows_its_role(string? role, string expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["Hosting:Role"] = role })
            .Build();

        Assert.Equal(expected, ServiceNames.Of(configuration));
    }

    /// <summary>
    /// Makes an event.
    /// </summary>
    /// <param name="level">The level.</param>
    /// <param name="template">The template.</param>
    /// <param name="exception">The exception.</param>
    /// <param name="properties">The properties.</param>
    /// <returns>The event.</returns>
    private static LogEvent Event(LogEventLevel level, string template, Exception? exception, params (string Name, object Value)[] properties)
        => new(
            Moment,
            level,
            exception,
            new MessageTemplateParser().Parse(template),
            properties.Select(static p => new LogEventProperty(p.Name, new ScalarValue(p.Value))));

    /// <summary>
    /// Writes an event.
    /// </summary>
    /// <param name="logEvent">The event.</param>
    /// <returns>Its line with the line break.</returns>
    private static string Format(LogEvent logEvent)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        new CompactEventFormatter().Format(logEvent, output);
        return output.ToString();
    }

    /// <summary>
    /// Reads a line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The object.</returns>
    private static JsonElement Parse(string line) => JsonElement.Parse(line);

    /// <summary>
    /// Reads a text of an event.
    /// </summary>
    /// <param name="json">The event.</param>
    /// <param name="name">The name.</param>
    /// <returns>The text.</returns>
    private static string? Text(JsonElement json, string name) => json.GetProperty(name).GetString();
}
