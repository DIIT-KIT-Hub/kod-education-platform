using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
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
    /// Tells the log at every start how live messages travel: through which Redis, or that several servers have none.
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
            return;
        }

        var count = services.GetRequiredService<IOptions<OrganizationOptions>>().Value.Servers;
        if (count > 1)
        {
            LogNoBackplane(logger, count);
        }
    }

    /// <summary>
    /// Logs the Redis in use.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="servers">Its hosts and ports.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Live messages go to every server through Redis at {Servers}")]
    private static partial void LogBackplane(ILogger logger, string servers);

    /// <summary>
    /// Logs that several servers have no backplane.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="servers">How many servers the cabinet has.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Organizations:Servers is {Servers} and Realtime:Redis:ConnectionString is not set: chat messages and notifications appear at once only for people connected to the server that sends them; the others see them when the page is read again")]
    private static partial void LogNoBackplane(ILogger logger, int servers);
}
