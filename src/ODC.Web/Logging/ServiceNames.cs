namespace ODC.Web.Logging;

/// <summary>
/// The name every log event carries as <c>Service</c>: which process of the cabinet wrote it. The logger is configured
/// before the services exist, so the role is read from its setting.
/// </summary>
internal static class ServiceNames
{
    /// <summary>
    /// The process that does everything.
    /// </summary>
    public const string All = "all";

    /// <summary>
    /// The setting of the process's role.
    /// </summary>
    private const string RoleSetting = "Hosting:Role";

    /// <summary>
    /// The name of this process: <c>web</c>, <c>worker</c>, <c>auth</c> or <c>all</c>. A role the start is about to refuse counts as
    /// <c>all</c>, so that the refusal can still be logged.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The name.</returns>
    public static string Of(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var role = configuration[RoleSetting]?.Trim();
        if (string.Equals(role, "Web", StringComparison.OrdinalIgnoreCase))
        {
            return "web";
        }

        if (string.Equals(role, "Auth", StringComparison.OrdinalIgnoreCase))
        {
            return "auth";
        }

        return string.Equals(role, "Worker", StringComparison.OrdinalIgnoreCase) ? "worker" : All;
    }
}
