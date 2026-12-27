using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// The gate of a maintenance (ADR 0011). While the cabinet is read-only it lets safe requests through and refuses every
/// change but those of addresses marked with <see cref="DuringMaintenanceAttribute"/>; while it is closed, everything but
/// the addresses marked <see cref="MaintenanceReach.Always"/>. A platform administrator who turned the bypass on
/// (<see cref="MaintenanceBypass"/>) passes. It stands after the sign-in, the language and the limits and before the
/// organization is chosen, so a refused request reads no organization's database (the addresses that stay open, the sign-in
/// above all, still do), and it judges a request only as it comes in: one under way when the maintenance begins is finished.
/// </summary>
/// <param name="next">The next middleware.</param>
/// <param name="state">The maintenance as this process knows it.</param>
/// <param name="bypass">The bypass of the platform administrators.</param>
/// <param name="time">The clock.</param>
/// <param name="metrics">Counts the refusals.</param>
/// <param name="throttle">Keeps the refusals, which anybody can cause, from filling the log.</param>
/// <param name="logger">The logger.</param>
public sealed partial class MaintenanceMiddleware(
    RequestDelegate next,
    MaintenanceState state,
    MaintenanceBypass bypass,
    TimeProvider time,
    OdcMetrics metrics,
    LogThrottle throttle,
    ILogger<MaintenanceMiddleware> logger)
{
    /// <summary>
    /// The mark of a request the gate refused, in the items of its context.
    /// </summary>
    private static readonly object RefusedItem = new();

    /// <summary>
    /// Tells whether the gate refused the request. Its line in the log is quiet then: the gate tells of its refusals once a
    /// minute, and a line per request of every open page would fill the log for the whole maintenance.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns><see langword="true"/> for a request refused because of the maintenance.</returns>
    public static bool Refused(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.ContainsKey(RefusedItem);
    }

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // One snapshot and one moment decide the whole request: the state may change meanwhile.
        var snapshot = state.Snapshot;
        var now = time.GetUtcNow();
        var phase = snapshot.PhaseAt(now);
        if (phase is not (MaintenancePhase.ReadOnly or MaintenancePhase.Full))
        {
            return next(context);
        }

        // Asked of every request, also of one that passes anyway: the answer is kept for the state of the maintenance, which
        // is read after the organization's permissions replaced those of the token.
        if (bypass.IsOn(context, snapshot) || Passes(context, phase))
        {
            return next(context);
        }

        var full = phase == MaintenancePhase.Full;
        var mode = full ? "full" : "read_only";
        metrics.RecordMaintenanceRefusal(mode);
        if (throttle.Count(full ? "maintenance-full" : "maintenance-read-only") is { } count)
        {
            LogRefused(logger, mode, count);
        }

        context.Items[RefusedItem] = true;
        return MaintenanceRefusal.WriteAsync(context, snapshot, now);
    }

    /// <summary>
    /// Whether the address of a request answers in a phase.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="phase">Read-only or closed.</param>
    /// <returns>The result. An address nothing is mapped at has no mark.</returns>
    private static bool Passes(HttpContext context, MaintenancePhase phase)
    {
        var reach = context.GetEndpoint()?.Metadata.GetMetadata<DuringMaintenanceAttribute>()?.Reach;
        return phase == MaintenancePhase.Full
            ? reach == MaintenanceReach.Always
            : reach is not null || !OrganizationMiddleware.Changes(context.Request);
    }

    /// <summary>
    /// Logs requests refused because of the maintenance.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="mode">What is refused.</param>
    /// <param name="count">The refused ones since the last line.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Maintenance ({Mode}): {Count} requests were refused with 503 since the last line")]
    private static partial void LogRefused(ILogger logger, string mode, int count);
}
