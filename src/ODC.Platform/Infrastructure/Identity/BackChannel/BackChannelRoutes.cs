namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// The addresses the authentication server (<c>Hosting:Role=Auth</c>) answers the web processes at, over a listener of its
/// own with mutual TLS: never through the proxy of the site.
/// </summary>
public static class BackChannelRoutes
{
    /// <summary>
    /// Renews a sign-in (POST): <see cref="RenewalRequest"/>, answered by <see cref="RenewalResponse"/>.
    /// </summary>
    public const string Renewals = "/internal/v1/renewals";

    /// <summary>
    /// Tells whether the server signs, and with which key (GET): <see cref="BackChannelHealth"/>.
    /// </summary>
    public const string Health = "/internal/v1/health";

    /// <summary>
    /// The header with the trace of the browser's request (32 hexadecimal digits), so the logs of both processes and the
    /// audit entries name one.
    /// </summary>
    public const string TraceHeader = "ODC-Trace-Id";
}
