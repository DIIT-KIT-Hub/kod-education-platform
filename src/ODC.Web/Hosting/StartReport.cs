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
    /// Logs the role with the numbers of the cabinet's processes and of those that issue the tokens.
    /// </summary>
    /// <param name="services">The application's services (built).</param>
    public static void ReportRole(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(StartReport));
        var role = services.GetRequiredService<IProcessRole>().Role;
        var organizations = services.GetRequiredService<IOptions<OrganizationOptions>>().Value;
        var processes = organizations.ProcessCount();
        var issuers = organizations.Issuers();
        LogRole(logger, role, processes, issuers);
    }

    /// <summary>
    /// Logs the role.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="role">What the process does.</param>
    /// <param name="processes">How many processes the cabinet has.</param>
    /// <param name="issuers">How many of them sign people in.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "This process runs as {Role} (Hosting:Role), one of {Processes} processes of the cabinet, of which {Issuers} sign people in")]
    private static partial void LogRole(ILogger logger, ProcessRole role, int processes, int issuers);
}
