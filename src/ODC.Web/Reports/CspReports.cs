using System.Collections.Frozen;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.Web.Logging;

namespace ODC.Web.Reports;

/// <summary>
/// What the browsers report about the Content-Security-Policy (audit WEB-07, ASVS 3.4.7): something the policy stopped — an
/// injected script, or a change of the client that no longer fits the policy — was known to nobody. The browser sends a
/// report without a sign-in or an antiforgery token, so anybody may: a report is small, changes nothing, and is a line of
/// the log at most once a minute for each directive. A browser with the Reporting API (<c>report-to</c>) sends a list of
/// reports as <c>application/reports+json</c>, the others (<c>report-uri</c>) one as <c>application/csp-report</c>; both are
/// told apart by their form, not by the media type.
/// </summary>
internal static partial class CspReports
{
    /// <summary>
    /// The largest body read, in bytes: a browser with the Reporting API sends what a page gathered in a minute at once.
    /// </summary>
    public const int MaxLength = 64 * 1024;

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
            "require-trusted-types-for", "trusted-types",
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
            .WorksDuringMaintenance("the client's page is served then too; a report is a line of the log")
            .ExcludeFromDescription();

    /// <summary>
    /// Reads what the reports of a request say.
    /// </summary>
    /// <param name="body">What the browser sent: a report (<c>application/csp-report</c>) or a list of them
    /// (<c>application/reports+json</c>).</param>
    /// <returns>Of each report the directive (<c>other</c> for an unknown one), what it stopped, the page and whether the policy
    /// is enforced or only reported; none when it is no report.</returns>
    internal static IReadOnlyList<(string Directive, string Blocked, string Page, bool Enforced)> Read(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 8 });
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                return
                [
                    .. root.EnumerateArray()
                        .Where(static report => report.ValueKind == JsonValueKind.Object && TextOf(report, "type") == "csp-violation" && HasObject(report, "body"))
                        .Select(static report => Describe(report.GetProperty("body"), "effectiveDirective", "blockedURL", "documentURL")),
                ];
            }

            return root.ValueKind == JsonValueKind.Object && HasObject(root, "csp-report")
                ? [Describe(root.GetProperty("csp-report"), "effective-directive", "blocked-uri", "document-uri")]
                : [];
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // Not JSON, or a text that is no valid UTF-16.
            return [];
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
        // The server would refuse the body itself while it is read, by an exception that is an error of the log each time
        // (review PIPE-02): a length told in advance is judged first, and a body without one as it goes over.
        if (context.Request.ContentLength > MaxLength)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var buffer = new byte[MaxLength + 1];
        int length;
        try
        {
            length = await context.Request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, context.RequestAborted);
        }
        catch (BadHttpRequestException exception)
        {
            return TypedResults.StatusCode(exception.StatusCode);
        }

        if (length > MaxLength)
        {
            return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var logger = loggerFactory.CreateLogger(typeof(CspReports));
        foreach (var report in Read(buffer.AsMemory(0, length)))
        {
            var count = throttle.Count((report.Enforced ? "csp:" : "csp-report-only:") + report.Directive);
            if (count is null)
            {
                continue;
            }

            if (report.Enforced)
            {
                LogViolation(logger, report.Directive, report.Blocked, report.Page, count.Value);
            }
            else
            {
                LogReportOnly(logger, report.Directive, report.Blocked, report.Page, count.Value);
            }
        }

        return TypedResults.NoContent();
    }

    /// <summary>
    /// What one report says.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="directive">The member that names the directive.</param>
    /// <param name="blocked">The member that names what was stopped.</param>
    /// <param name="page">The member that names the page.</param>
    /// <returns>The directive, what it stopped, the page, and whether the policy is enforced.</returns>
    private static (string Directive, string Blocked, string Page, bool Enforced) Describe(JsonElement report, string directive, string blocked, string page)
    {
        var name = TextOf(report, directive);
        if (name.Length == 0)
        {
            name = TextOf(report, "violated-directive").Split(' ')[0];
        }

        return (Directives.TryGetValue(name, out var known) ? known : "other", OriginOf(TextOf(report, blocked)), PathOf(TextOf(report, page)), TextOf(report, "disposition") != "report");
    }

    /// <summary>
    /// Whether an object has a member that is an object.
    /// </summary>
    /// <param name="parent">The object.</param>
    /// <param name="name">The member.</param>
    /// <returns>The result.</returns>
    private static bool HasObject(JsonElement parent, string name) => parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object;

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
    /// The page of a report, without its host and query, nor the code of a printed copy in it (<see cref="SecretPaths"/>;
    /// review R4-E03).
    /// </summary>
    /// <param name="page">The address of the page.</param>
    /// <returns>The path.</returns>
    private static string PathOf(string page) => Uri.TryCreate(page, UriKind.Absolute, out var uri) ? Cut(SecretPaths.Hide(uri.AbsolutePath)) : string.Empty;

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

    /// <summary>
    /// Logs what a policy that is only reported would stop.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="directive">The directive.</param>
    /// <param name="blocked">What would be stopped.</param>
    /// <param name="page">The page.</param>
    /// <param name="count">The reports about the directive since the last line.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "A browser reported that {Directive} of the Content-Security-Policy-Report-Only would stop {Blocked} on {Page}; {Count} such reports since the last line")]
    private static partial void LogReportOnly(ILogger logger, string directive, string blocked, string page, int count);
}
