using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Modules;

namespace ODC.Web.Hosting;

/// <summary>
/// Tells the log at every start what this process does (<c>Hosting:Role</c>).
/// </summary>
internal static partial class StartReport
{
    /// <summary>
    /// Logs the role with the number of the cabinet's processes.
    /// </summary>
    /// <param name="services">The application's services (built).</param>
    public static void ReportRole(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(StartReport));
        var role = services.GetRequiredService<IProcessRole>().Role;
        var processes = services.GetRequiredService<IOptions<OrganizationOptions>>().Value.ProcessCount();
        LogRole(logger, role, processes);
    }

    /// <summary>
    /// Logs the role.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="role">What the process does.</param>
    /// <param name="processes">How many processes the cabinet has.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "This process runs as {Role} (Hosting:Role), one of {Processes} processes of the cabinet")]
    private static partial void LogRole(ILogger logger, ProcessRole role, int processes);
}
