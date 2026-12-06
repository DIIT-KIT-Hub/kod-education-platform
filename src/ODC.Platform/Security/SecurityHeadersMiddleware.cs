namespace ODC.Platform.Security;

/// <summary>
/// Adds security headers to every response, including a strict Content-Security-Policy.
/// No inline scripts and no <c>eval</c> are allowed: the official signing library is asm.js without dynamic code execution.
/// No inline <c>&lt;style&gt;</c> either (the editors' base styles are in the client's global stylesheet); only style
/// attributes stay allowed (<c>style-src-attr</c>): the sanitized news HTML keeps text alignment and table column widths.
/// <c>connect-src 'self'</c> covers the site's own WebSocket (CSP Level 3), so no host from the request goes into the
/// policy. API answers are never cached unless the endpoint chose otherwise (they carry personal data).
/// </summary>
/// <param name="next">The next middleware.</param>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    /// <summary>
    /// The Content-Security-Policy of every response.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; style-src-attr 'unsafe-inline'; img-src 'self' data: blob:; " +
        "font-src 'self'; connect-src 'self'; worker-src 'self'; manifest-src 'self'; object-src 'none'; base-uri 'self'; " +
        "form-action 'self'; frame-ancestors 'none'; upgrade-insecure-requests";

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

        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=(), interest-cohort=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        if (http.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(headers.CacheControl))
        {
            headers.CacheControl = "no-store";
        }

        return Task.CompletedTask;
    }
}
