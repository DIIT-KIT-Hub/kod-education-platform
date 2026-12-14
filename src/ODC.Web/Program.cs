using System.Globalization;
using ODC.Platform.Infrastructure;
using ODC.Platform.Modules;
using ODC.SharedKernel.Localization;
using ODC.Web.Composition;
using ODC.Web.Hosting;
using ODC.Web.Logging;
using Serilog;

// Ukrainian outside of requests too (background services, startup), whatever the server OS language is.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(Languages.CultureOf(Languages.Ukrainian));

// Until the host builds its logger, startup failures go to the console.
Log.Logger = new LoggerConfiguration().WriteTo.Console(formatProvider: CultureInfo.InvariantCulture).CreateBootstrapLogger();

try
{
    // "migrate", "backup", "restore", "rotate-passwords", "trust-list": the operator's work, then stop (OperatorCommands).
    var (command, hostArguments) = OperatorCommands.Parse(args);
    if (command is not null && OperatorCommands.RefuseAccount(!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess, Environment.GetEnvironmentVariable("ODC_ALLOW_ROOT")) is { } refusal)
    {
        await Console.Error.WriteLineAsync(refusal);
        return 2;
    }

    var builder = WebApplication.CreateBuilder(hostArguments);
    builder.AddApplicationLogging();

    // The modules of the cabinet: the platform takes their data, services, seeds and endpoints from them.
    ModuleCatalog.Use(ApplicationModules.All);
    builder.Services
        .AddApplication()
        .AddInfrastructure(builder.Configuration, builder.Environment)
        .AddWebServices(builder.Configuration)
        .AddSettingsValidation();

    var app = builder.Build();

    // Outside Development a runtime without the security fixes this release relies on stops the start and every
    // command (review R7-V03; in Development a warning).
    if (RuntimeVersion.Check(app.Services) is { } outdated)
    {
        await Console.Error.WriteLineAsync(outdated);
        return 2;
    }

    // Wrong settings stop here, before a database is migrated or seeded with them (SettingsValidation).
    await app.Services.ValidateSettingsAsync();

    // The start and the commands run as the account that owns the data folders (Unix; review R5-T04): another one would
    // leave keys, files, backups or archives the service cannot read.
    if (DataFolders.Check(app.Services) is { } foreign)
    {
        await Console.Error.WriteLineAsync(foreign);
        return 2;
    }

    if (command is not null)
    {
        // The host is not started for a command, so Ctrl+C is not hooked by it: the first one cancels the command (its
        // steps undo what they began: a restore puts the old database back), a second one ends the process (review R5-N08).
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, press) =>
        {
            if (!stop.IsCancellationRequested)
            {
                press.Cancel = true;
                Console.Error.WriteLine("Stopping… (press Ctrl+C again to end at once)");
                stop.Cancel();
            }
        };

        // A command stopped by its service manager, a closed terminal or a quit key ends the same way (review R5-N08):
        // the first SIGTERM, SIGHUP or SIGQUIT cancels it like the first Ctrl+C, so a restore puts the old database back
        // instead of dying between the swap of the database and that of the files; a second signal ends the process.
        using var terminated = OperatorCommands.CancelOnSignals(stop, Console.Error);
        return await OperatorCommands.RunAsync(app.Services, command, Console.Out, Console.Error, stop.Token);
    }

    await app.InitializeDatabaseAsync();
    app.UseWebPipeline();
    await app.RunAsync();
    return 0;
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    Log.Fatal(exception, "The application failed to start");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
