namespace ODC.Platform.Modules;

/// <summary>
/// The tags of the health checks, those the host registers and those a module does.
/// </summary>
public static class HealthCheckTags
{
    /// <summary>
    /// The tag of the checks the readiness endpoint (<c>/health/ready</c>) runs.
    /// </summary>
    public const string Ready = "ready";
}
