using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;

namespace ODC.Platform.Endpoints;

/// <summary>
/// The addresses of the authentication server as a web process sees them. The proxy sends them there
/// (<c>deploy/nginx/odc.conf</c>); one that reaches a web process means the proxy is wrong. It is answered 404 and told in the
/// log, never served or passed on: nobody could sign in and the reason would stay hidden.
/// </summary>
internal static partial class AuthServerAddresses
{
    /// <summary>
    /// The first segments of its addresses under <see cref="ApiRoutes.Root"/>. The photo of the profile is the web process's own.
    /// </summary>
    private static readonly string[] Areas = ["auth", "profile", "sign-in-providers"];

    /// <summary>
    /// Maps a refusal for every address of the authentication server. Nothing is read of the sign-in there, so a request sent
    /// to the wrong process renews nothing. An address this process does answer is more precise and goes before it.
    /// </summary>
    /// <param name="endpoints">The host.</param>
    public static void MapMisroutedAddresses(this IEndpointRouteBuilder endpoints)
    {
        foreach (var area in Areas)
        {
            endpoints.Map($"{ApiRoutes.Root}/{area}/{{**path}}", Refuse)
                .AllowAnonymous()
                .WithMetadata(new WithoutSignInAttribute())
                .ExcludeFromDescription();
        }
    }

    /// <summary>
    /// Answers a request the proxy sent to the wrong process.
    /// </summary>
    /// <param name="throttle">Keeps what anybody can cause from filling the log.</param>
    /// <param name="loggers">Makes the logger.</param>
    /// <returns>404.</returns>
    private static ProblemHttpResult Refuse(LogThrottle throttle, ILoggerFactory loggers)
    {
        if (throttle.Count("misrouted-authentication") is { } count)
        {
            var logger = loggers.CreateLogger(typeof(AuthServerAddresses));
            LogMisrouted(logger, count);
        }

        return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// Logs the requests the proxy sent to the wrong process.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The requests since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The proxy sends addresses of the authentication server (/api/v1/auth, /api/v1/profile, /api/v1/sign-in-providers) to this web process: {Count} such requests were answered 404 since the last line. Send them to the process with Hosting:Role=Auth (deploy/nginx/odc.conf)")]
    private static partial void LogMisrouted(ILogger logger, int count);
}
