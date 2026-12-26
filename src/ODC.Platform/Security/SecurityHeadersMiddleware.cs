namespace ODC.Platform.Security;

/// <summary>
/// Adds security headers to every response, including a strict Content-Security-Policy.
/// No inline scripts and no <c>eval</c> are allowed: the official signing library is asm.js without dynamic code execution.
/// No inline <c>&lt;style&gt;</c> either (the editors' base styles are in the client's global stylesheet); only style
/// attributes stay allowed (<c>style-src-attr</c>): the sanitized news HTML keeps text alignment and table column widths.
/// <c>connect-src 'self'</c> covers the site's own WebSocket (CSP Level 3), so no host from the request goes into the
/// policy. API answers are never cached unless the endpoint chose otherwise (they carry personal data). The client's
/// Web Workers (<c>/assets/workers/</c>) get a policy of their own (a dedicated worker takes the policy of its script's
/// response): the signing worker runs the IIT library only from <c>blob:</c> URLs of the bytes it checked against their
/// SHA-256 (review I10), so nothing it did not check can be imported there. The worker that reads a PDF for the viewer
/// (<c>/assets/pdf/</c>) gets a policy of its own too: it parses files people upload, so it may reach nothing at all.
/// Browsers report what a policy stopped to <see cref="ReportPath"/> (audit WEB-07), by the Reporting API (<c>report-to</c>)
/// or, those without it, by <c>report-uri</c>. Trusted Types are only reported (<see cref="ReportOnlyPolicy"/>), not enforced:
/// the viewer and the signing start their workers from plain addresses, which <c>require-trusted-types-for</c> refuses. The
/// headers are written as the response starts, so the answer to a failure, which clears the headers, carries them too.
/// </summary>
/// <param name="next">The next middleware.</param>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    /// <summary>
    /// Where the browsers report what a policy stopped (the host maps it).
    /// </summary>
    public const string ReportPath = "/csp-reports";

    /// <summary>
    /// The endpoint of the Reporting API the policies name (<c>report-to</c>).
    /// </summary>
    public const string ReportingEndpoints = "csp=\"" + ReportPath + "\"";

    /// <summary>
    /// The Content-Security-Policy of every response.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; style-src-attr 'unsafe-inline'; img-src 'self' data: blob:; " +
        "font-src 'self'; connect-src 'self'; worker-src 'self'; manifest-src 'self'; object-src 'none'; base-uri 'none'; " +
        "form-action 'self'; frame-ancestors 'none'; upgrade-insecure-requests; " + Reporting;

    /// <summary>
    /// What the pages do not keep yet and the browsers only report (<c>Content-Security-Policy-Report-Only</c>): Trusted Types.
    /// </summary>
    public const string ReportOnlyPolicy = "require-trusted-types-for 'script'; " + Reporting;

    /// <summary>
    /// The Content-Security-Policy of the client's Web Workers: scripts only from <c>blob:</c> (the checked library),
    /// requests only to the site itself (the trust list, the relay), nothing else.
    /// </summary>
    public const string WorkerContentSecurityPolicy =
        "default-src 'none'; script-src blob:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; " + Reporting;

    /// <summary>
    /// The folder of the client's Web Workers (the client's build writes them there: <c>vite.config.ts</c>).
    /// </summary>
    public const string WorkersPath = "/assets/workers";

    /// <summary>
    /// The Content-Security-Policy of the worker that reads a PDF for the viewer (pdf.js): no requests, no further scripts,
    /// only WebAssembly, which its decoders of scanned images (JBIG2, JPEG 2000) are compiled to. The page hands it the
    /// file and the decoders, so a PDF that took the worker over could neither send the document anywhere nor load code.
    /// </summary>
    public const string PdfWorkerContentSecurityPolicy =
        "default-src 'none'; script-src 'wasm-unsafe-eval'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; " + Reporting;

    /// <summary>
    /// The folder of the PDF viewer's worker and its data (the client's build writes them there: <c>vite.config.ts</c>).
    /// </summary>
    public const string PdfPath = "/assets/pdf";

    /// <summary>
    /// The policy of the worker that shows the notifications of the browser (<see cref="PushWorkerPath"/>): it draws the
    /// cabinet's icon and neither calls anything nor loads code.
    /// </summary>
    public const string PushWorkerContentSecurityPolicy =
        "default-src 'none'; img-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; " + Reporting;

    /// <summary>
    /// The service worker of the notifications (the client's <c>public/push-worker.js</c>). It lies at the root, since a
    /// service worker opens only pages under its own folder.
    /// </summary>
    public const string PushWorkerPath = "/push-worker.js";

    /// <summary>
    /// The end of every policy: where its violations go. A browser that knows <c>report-to</c> ignores <c>report-uri</c>.
    /// </summary>
    private const string Reporting = "report-uri " + ReportPath + "; report-to csp";

    /// <summary>
    /// Processes the request.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task that completes when the response is produced.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.OnStarting(ApplyHeadersAsync, context);
        return next(context);
    }

    /// <summary>
    /// Writes the headers right before the response starts.
    /// </summary>
    /// <param name="state">The HTTP context.</param>
    /// <returns>A completed task.</returns>
    private static Task ApplyHeadersAsync(object state)
    {
        var http = (HttpContext)state;
        var headers = http.Response.Headers;

        // Every 401 names its challenge (RFC 9110 §15.5.2), whoever wrote it.
        BearerChallenge.Complete(http.Response);

        // A body refused for its size is not read, and the server ends the connection once it meets the limit while
        // skipping what was sent. The answer says so: a proxy that was not told kept the connection for the next
        // request, which then failed with 502 (found by the test of the stack, 2026-12-26). HTTP/2 has no such header.
        if (http.Response.StatusCode == StatusCodes.Status413PayloadTooLarge && !HttpProtocol.IsHttp2(http.Request.Protocol) && !HttpProtocol.IsHttp3(http.Request.Protocol))
        {
            headers.Connection = "close";
        }

        var policy = PolicyOf(http.Request.Path);
        headers.ContentSecurityPolicy = policy;
        if (policy == ContentSecurityPolicy)
        {
            headers.ContentSecurityPolicyReportOnly = ReportOnlyPolicy;
        }

        headers["Reporting-Endpoints"] = ReportingEndpoints;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        if (http.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(headers.CacheControl))
        {
            headers.CacheControl = "no-store";
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The policy of an address: the client's workers have their own, everything else the site's.
    /// </summary>
    /// <param name="path">The path of the request.</param>
    /// <returns>The Content-Security-Policy.</returns>
    private static string PolicyOf(PathString path)
    {
        if (path.StartsWithSegments(WorkersPath, StringComparison.OrdinalIgnoreCase))
        {
            return WorkerContentSecurityPolicy;
        }

        if (path.Equals(PushWorkerPath, StringComparison.OrdinalIgnoreCase))
        {
            return PushWorkerContentSecurityPolicy;
        }

        return path.StartsWithSegments(PdfPath, StringComparison.OrdinalIgnoreCase) ? PdfWorkerContentSecurityPolicy : ContentSecurityPolicy;
    }
}
