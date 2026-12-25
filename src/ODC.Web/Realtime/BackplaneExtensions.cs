using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using ODC.Platform.Modules;

namespace ODC.Web.Realtime;

/// <summary>
/// The backplane of SignalR for several servers: with it a message for a person reaches them on whichever server their
/// browser is connected to; without it, only on the server that sends it.
/// </summary>
internal static partial class BackplaneExtensions
{
    /// <summary>
    /// Adds the Redis backplane when <c>Realtime:Redis:ConnectionString</c> is set, else nothing.
    /// </summary>
    /// <param name="signalR">SignalR's builder.</param>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The builder.</returns>
    public static ISignalRServerBuilder AddBackplane(this ISignalRServerBuilder signalR, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(signalR);
        if (!RealtimeOptions.HasBackplane(configuration))
        {
            return signalR;
        }

        signalR.AddStackExchangeRedis();
        signalR.Services.AddSingleton<RedisBackplane>();
        signalR.Services.AddSingleton<IBackplaneConnection>(static sp => sp.GetRequiredService<RedisBackplane>());
        signalR.Services.AddOptions<RedisOptions>().Configure<RedisBackplane>(static (redis, backplane) => redis.ConnectionFactory = _ => backplane.ConnectAsync());
        signalR.Services.AddSingleton<BackplaneHealthCheck>();
        signalR.Services.AddHealthChecks().AddCheck<BackplaneHealthCheck>("live-backplane", tags: [HealthCheckTags.Ready]);
        return signalR;
    }

    /// <summary>
    /// Tells the log at every start through which Redis the live messages travel; one process needs none, and several without
    /// one do not start (<see cref="RealtimeSettings"/>).
    /// </summary>
    /// <param name="services">The application's services (built).</param>
    public static void ReportBackplane(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(BackplaneExtensions));
        if (services.GetService<RedisBackplane>() is { } backplane)
        {
            var servers = backplane.Servers;
            LogBackplane(logger, servers);
        }
    }

    /// <summary>
    /// Logs the Redis in use.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="servers">Its hosts and ports.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Live messages go to every server through Redis at {Servers}")]
    private static partial void LogBackplane(ILogger logger, string servers);
}
