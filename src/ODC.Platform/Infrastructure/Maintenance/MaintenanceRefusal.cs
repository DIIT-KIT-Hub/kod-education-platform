using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// The one answer to a request a maintenance does not let through (ADR 0011): 503 problem details with a <c>code</c>, the
/// state of the maintenance in the member <c>maintenance</c> and <c>Retry-After</c>; the addresses of SCIM get the same
/// refusal in the protocol's own form. It never touches the sign-in: whoever was signed in still is.
/// </summary>
internal static class MaintenanceRefusal
{
    /// <summary>
    /// The error code of a change refused while the cabinet is read-only.
    /// </summary>
    public const string ReadOnlyCode = "maintenance_read_only";

    /// <summary>
    /// The error code of anything refused while the cabinet is closed.
    /// </summary>
    public const string FullCode = "maintenance";

    /// <summary>
    /// The media type of SCIM (RFC 7644, §3.1).
    /// </summary>
    private const string ScimMediaType = "application/scim+json";

    /// <summary>
    /// The schema of a refusal of SCIM (RFC 7644, §3.12).
    /// </summary>
    private const string ScimErrorSchema = "urn:ietf:params:scim:api:messages:2.0:Error";

    /// <summary>
    /// The shortest wait until the planned end, before the scatter.
    /// </summary>
    private static readonly TimeSpan ShortestWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The longest wait until the planned end, before the scatter: the work may be done earlier than planned.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How the refusal of SCIM is written: letters of every script as they are.
    /// </summary>
    private static readonly JsonSerializerOptions ScimWriting = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    /// <summary>
    /// Writes the refusal.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="snapshot">The maintenance as the process knows it.</param>
    /// <param name="now">The moment the gate judged the request at.</param>
    /// <returns>A task.</returns>
    public static Task WriteAsync(HttpContext context, MaintenanceSnapshot snapshot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(snapshot);
        EndConnectionOfUnreadBody(context);
        return ScimDefaults.IsFor(context) ? WriteScimAsync(context, Refuse(context, snapshot, now).Detail) : Describe(context, snapshot, now).ExecuteAsync(context);
    }

    /// <summary>
    /// The refusal as a result, for an address that finds out only while it works that it would change something.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="snapshot">The maintenance as the process knows it.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The refusal; its headers are set already.</returns>
    public static ProblemHttpResult Describe(HttpContext context, MaintenanceSnapshot snapshot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(snapshot);
        var (code, detail) = Refuse(context, snapshot, now);
        return TypedResults.Problem(
            detail: detail,
            statusCode: StatusCodes.Status503ServiceUnavailable,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = code,
                ["maintenance"] = MaintenanceNoticeDto.From(snapshot, now, Languages.Current == Languages.English),
                ["traceId"] = OdcTelemetry.CurrentTraceId() ?? context.TraceIdentifier,
            });
    }

    /// <summary>
    /// Names the refusal and writes its headers.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="snapshot">The maintenance.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The code and what the refusal says.</returns>
    private static (string Code, string Detail) Refuse(HttpContext context, MaintenanceSnapshot snapshot, DateTimeOffset now)
    {
        var full = snapshot.PhaseAt(now) == MaintenancePhase.Full;
        var code = full ? FullCode : ReadOnlyCode;
        var detail = full
            ? Texts.T("Триває обслуговування кабінету. Спробуйте пізніше.")
            : Texts.T("Триває обслуговування кабінету: зараз його можна лише читати. Зміни не збережено — повторіть їх після завершення.");

        // For the request's line in the log, also where no problem details are written.
        RequestStatistics.Current?.Answered(code);
        context.Response.Headers.CacheControl = "no-store";
        RetryAfter.Write(context.Response, WaitFor(snapshot, now));
        return (code, detail);
    }

    /// <summary>
    /// Works out when to ask again: at the planned end, but neither at once nor much later, since the work may be done
    /// earlier; in a minute or two once the planned end has passed. A scatter keeps the clients from coming back together.
    /// </summary>
    /// <param name="snapshot">The maintenance.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The time to wait.</returns>
    private static TimeSpan WaitFor(MaintenanceSnapshot snapshot, DateTimeOffset now)
    {
        if (snapshot.IsOverrunAt(now))
        {
            return TimeSpan.FromSeconds(RandomNumberGenerator.GetInt32(60, 121));
        }

        var left = Math.Clamp((snapshot.EndsAt - now).TotalSeconds, ShortestWait.TotalSeconds, LongestWait.TotalSeconds);
        return TimeSpan.FromSeconds(left + RandomNumberGenerator.GetInt32(0, 31));
    }

    /// <summary>
    /// Says that the connection ends when the body of the refused request was not read: the server may give up skipping a
    /// large one, and a proxy that was not told would send the next request over that connection
    /// (<see cref="SecurityHeadersMiddleware"/> does the same for 413). HTTP/2 and HTTP/3 have no such header.
    /// </summary>
    /// <param name="context">The request.</param>
    private static void EndConnectionOfUnreadBody(HttpContext context)
    {
        var request = context.Request;
        var hasBody = context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? request.ContentLength > 0;
        if (hasBody && !HttpProtocol.IsHttp2(request.Protocol) && !HttpProtocol.IsHttp3(request.Protocol))
        {
            context.Response.Headers.Connection = "close";
        }
    }

    /// <summary>
    /// Writes the refusal in the form of SCIM: identity systems read nothing else.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="detail">What the refusal says.</param>
    /// <returns>A task.</returns>
    private static Task WriteScimAsync(HttpContext context, string detail)
    {
        var body = new JsonObject
        {
            ["schemas"] = new JsonArray(ScimErrorSchema),
            ["status"] = StatusCodes.Status503ServiceUnavailable.ToString(CultureInfo.InvariantCulture),
            ["detail"] = detail,
        };
        return TypedResults.Text(JsonSerializer.SerializeToUtf8Bytes(body, ScimWriting), ScimMediaType, StatusCodes.Status503ServiceUnavailable).ExecuteAsync(context);
    }
}
