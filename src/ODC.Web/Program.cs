using System.Globalization;
using ODC.Platform.Infrastructure;
using ODC.Platform.Modules;
using ODC.Processing.Core.Security;
using ODC.SharedKernel.Localization;
using ODC.Web.BackChannel;
using ODC.Web.Composition;
using ODC.Web.Hosting;
using ODC.Web.Logging;
using ODC.Web.Realtime;
using ODC.Web.Telemetry;
using Serilog;

// Before a secret is read: the system is told not to write this process's memory to a file, whatever ends it (security
// test of 2026-12-28, W4A-02).
MemoryDumps.Disable(Environment.GetEnvironmentVariable(MemoryDumps.AllowVariable));

// Ukrainian outside of requests too (background services, startup), whatever the server OS language is.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(Languages.CultureOf(Languages.Ukrainian));

// Until the host builds its logger, startup failures go to the console.
Log.Logger = new LoggerConfiguration().WriteTo.Console(formatProvider: CultureInfo.InvariantCulture).CreateBootstrapLogger();

// "migrate", "backup", "restore", "rotate-passwords", "trust-list"…: the operator's work, then stop (OperatorCommands).
var (command, hostArguments) = OperatorCommands.Parse(args);

// Until the settings are checked nothing outside the process is asked, so what fails is a setting: exit 2, which a service
// manager does not repeat (deploy/odc.service).
var configured = false;

try
{
    if (command is not null && OperatorCommands.RefuseAccount(!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess, Environment.GetEnvironmentVariable("ODC_ALLOW_ROOT")) is { } refusal)
    {
        await Console.Error.WriteLineAsync(refusal);
        return 2;
    }

    var builder = WebApplication.CreateBuilder(hostArguments);

    // Before anything reads a setting: the secrets of the service, when systemd hands them over.
    ServiceCredentials.Add(builder.Configuration, Environment.GetEnvironmentVariable(ServiceCredentials.Variable));
    builder.AddApplicationLogging();
    builder.AddApplicationTelemetry();

    // The modules of the cabinet: the platform takes their data, services, seeds and endpoints from them. What this process
    // does (Hosting:Role) is registered first, since the rest depends on it; an operator's command runs in any role, for it
    // starts no background service and answers no request.
    ModuleCatalog.Use(ApplicationModules.All);
    builder.Services
        .AddProcessRole(ProcessRoles.Read(builder.Configuration))
        .AddApplication()
        .AddInfrastructure(builder.Configuration, builder.Environment)
        .AddHostServices(builder.Configuration)
        .AddSettingsValidation(isCommand: command is not null);

    // The listener of the web processes' questions (an authentication server only; a command listens to nothing).
    if (command is null)
    {
        builder.AddBackChannelListener();
    }

    var app = builder.Build();

    // Outside Development a runtime without the security fixes this release relies on stops the start and every
    // command (review R7-V03; in Development a warning).
    if (RuntimeVersion.Check(app.Services) is { } outdated)
    {
        await Console.Error.WriteLineAsync(outdated);
        return 2;
    }

    // Wrong settings stop here, before a database is migrated or seeded with them (SettingsValidation): the start and a
    // command name them and exit 2 (review R4-W05).
    if (command is null)
    {
        await app.Services.ValidateSettingsAsync();
    }
    else if (!await OperatorCommands.CheckSettingsAsync(app.Services, Console.Error))
    {
        return 2;
    }

    configured = true;

    // The start and the commands run as the account that owns the data folders (Unix; review R5-T04): another one would
    // leave keys, files, backups or archives the service cannot read.
    if (DataFolders.Check(app.Services) is { } foreign)
    {
        await Console.Error.WriteLineAsync(foreign);
        return 2;
    }

    if (command is not null)
    {
        // The host is not started for a command, so Ctrl+C is not hooked by it: the first one cancels the command, a
        // second one ends the process (review R5-N08). A cancelled step undoes what it began — a restore that has not
        // begun to replace the organization's data leaves it as it was. Once the replacement began, nothing is put back:
        // the restored database and files take their place, and a replacement that was cut off between the two is marked
        // on the disk and finished by the next start, backup, restore or resumption (reviews R5-N08, R5-Z01).
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, press) => OperatorCommands.Stop(stop, press, Console.Error);

        // A command stopped by its service manager, a closed terminal or a quit key ends the same way (review R5-N08):
        // the first SIGTERM, SIGHUP or SIGQUIT cancels it like the first Ctrl+C, instead of ending the process in the
        // middle of a step; a second signal ends the process.
        using var terminated = OperatorCommands.CancelOnSignals(stop, Console.Error);
        return await OperatorCommands.RunAsync(app.Services, command, Console.Out, Console.Error, stop.Token);
    }

    DataFolders.WarnOpen(app.Services);
    StartReport.ReportRole(app.Services);
    BackplaneExtensions.ReportBackplane(app.Services);
    await app.InitializeDatabaseAsync();
    app.UseHostPipeline();
    await app.RunAsync();
    return 0;
}
catch (Exception exception) when ((command is not null || !configured) && exception is not HostAbortedException)
{
    // Before the command ran (its own failures are exit codes) or the start touched anything: the settings the host is
    // built from and their checks.
    Log.Fatal(exception, "{Work} could not start", command is null ? "The application" : $"The command {command[0]}");
    await Console.Error.WriteLineAsync(OperatorCommands.DescribeRefusal(exception, start: command is null));
    return 2;
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    // Logged for the operator and ended as a failed start, which a service manager repeats (any code but 2). Never thrown
    // on: an exception nobody handles ends the process with an abort, and the system may then write its memory, with
    // every secret in it, to a file (security test of 2026-12-28, W4A-02).
    Log.Fatal(exception, "The application failed to start");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
