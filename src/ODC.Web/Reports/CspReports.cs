using System.Collections.Frozen;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;

namespace ODC.Web.Reports;

/// <summary>
/// What the browsers report about the Content-Security-Policy (audit WEB-07, ASVS 3.4.7): something the policy stopped — an
/// injected script, or a change of the client that no longer fits the policy — was known to nobody. The browser sends a
/// report without a sign-in or an antiforgery token, so anybody may: a report is small, changes nothing, and is a line of
/// the log at most once a minute for each directive.
/// </summary>
internal static partial class CspReports
{
    /// <summary>
    /// The largest report read, in bytes.
    /// </summary>
    public const int MaxLength = 16 * 1024;

    /// <summary>
    /// The longest value of a report that is logged.
    /// </summary>
    private const int MaxValueLength = 200;

    /// <summary>
    /// The directives a report may name; any other text counts as one kind, so nobody grows the log's counters.
    /// </summary>
    private static readonly FrozenSet<string> Directives = FrozenSet.ToFrozenSet(
        [
            "default-src", "script-src", "script-src-elem", "script-src-attr", "style-src", "style-src-elem", "style-src-attr", "img-src", "font-src",
            "connect-src", "worker-src", "manifest-src", "media-src", "frame-src", "child-src", "object-src", "base-uri", "form-action", "frame-ancestors",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Maps the address the policies name (<see cref="SecurityHeadersMiddleware.ReportPath"/>).
    /// </summary>
    /// <param name="app">The endpoints.</param>
    public static void MapCspReports(this IEndpointRouteBuilder app)
        => app.MapPost(SecurityHeadersMiddleware.ReportPath, ReceiveAsync)
            .AllowAnonymous()
            .WithMetadata(new WithoutSignInAttribute(), new RequestSizeLimitAttribute(MaxLength))
            .ExcludeFromDescription();

    /// <summary>
    /// Reads what a report says.
    /// </summary>
    /// <param name="report">The report as the browser sent it (<c>application/csp-report</c>).</param>
    /// <returns>The directive (<c>other</c> for an unknown one), what it stopped and the page, or <see langword="null"/> when
    /// it is no report.</returns>
    internal static (string Directive, string Blocked, string Page)? Read(ReadOnlyMemory<byte> report)
    {
        try
        {
            using var document = JsonDocument.Parse(report, new JsonDocumentOptions { MaxDepth = 8 });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("csp-report", out var body)
                || body.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var directive = TextOf(body, "effective-directive");
            if (directive.Length == 0)
            {
                directive = TextOf(body, "violated-directive").Split(' ')[0];
            }

            return (Directives.TryGetValue(directive, out var known) ? known : "other", OriginOf(TextOf(body, "blocked-uri")), PathOf(TextOf(body, "document-uri")));
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // Not JSON, or a text that is no valid UTF-16.
            return null;
        }
    }

    /// <summary>
    /// Receives a report.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="throttle">Keeps the reports from filling the log.</param>
    /// <param name="loggerFactory">Makes the logger.</param>
    /// <returns>204, whatever was sent; 413 for a body that is no report by its size.</returns>
    private static async Task<IResult> ReceiveAsync(HttpContext context, LogThrottle throttle, ILoggerFactory loggerFactory)
    {
        var buffer = new byte[MaxLength + 1];
        var length = await context.Request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, context.RequestAborted);
        if (length > MaxLength)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        if (Read(buffer.AsMemory(0, length)) is { } report && throttle.Count("csp:" + report.Directive) is { } count)
        {
            var logger = loggerFactory.CreateLogger(typeof(CspReports));
            LogViolation(logger, report.Directive, report.Blocked, report.Page, count);
        }

        return TypedResults.NoContent();
    }

    /// <summary>
    /// A text member of a report.
    /// </summary>
    /// <param name="body">The report.</param>
    /// <param name="name">The member.</param>
    /// <returns>The text, or an empty one.</returns>
    private static string TextOf(JsonElement body, string name)
        => body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    /// <summary>
    /// What was stopped, without the path and the query of an address: they may name a person's document.
    /// </summary>
    /// <param name="blocked">The address, or a word (<c>inline</c>, <c>eval</c>).</param>
    /// <returns>The scheme and host, or the word.</returns>
    private static string OriginOf(string blocked)
        => Cut(Uri.TryCreate(blocked, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "ws" or "wss" ? uri.GetLeftPart(UriPartial.Authority) : blocked.Split(':', 2)[0]);

    /// <summary>
    /// The page of a report, without its host and query.
    /// </summary>
    /// <param name="page">The address of the page.</param>
    /// <returns>The path.</returns>
    private static string PathOf(string page) => Uri.TryCreate(page, UriKind.Absolute, out var uri) ? Cut(uri.AbsolutePath) : string.Empty;

    /// <summary>
    /// Cuts a value to a length a line of the log can carry.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>At most that much of it.</returns>
    private static string Cut(string value) => value.Length <= MaxValueLength ? value : value[..MaxValueLength];

    /// <summary>
    /// Logs a violation of the policy.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="directive">The directive.</param>
    /// <param name="blocked">What was stopped.</param>
    /// <param name="page">The page.</param>
    /// <param name="count">The reports about the directive since the last line.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "A browser reported that {Directive} of the Content-Security-Policy stopped {Blocked} on {Page}; {Count} such reports since the last line")]
    private static partial void LogViolation(ILogger logger, string directive, string blocked, string page, int count);
}
