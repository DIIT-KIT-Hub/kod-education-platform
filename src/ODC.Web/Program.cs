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

    // Wrong settings stop here, before a database is migrated or seeded with them (SettingsValidation).
    await app.Services.ValidateSettingsAsync();
    if (command is not null)
    {
        return await OperatorCommands.RunAsync(app.Services, command, Console.Out, Console.Error, app.Lifetime.ApplicationStopping);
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
