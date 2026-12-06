using System.Globalization;
using System.Runtime.CompilerServices;
using ODC.Platform.Modules;
using ODC.Web.Composition;

namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// Runs the tests in Ukrainian, the source language of the interface texts, whatever the machine language is.
/// </summary>
internal static class TestCulture
{
    /// <summary>
    /// Sets the default culture of the test threads.
    /// </summary>
    [ModuleInitializer]
    internal static void Initialize()
    {
        var ukrainian = CultureInfo.GetCultureInfo("uk-UA");
        CultureInfo.DefaultThreadCurrentCulture = ukrainian;
        CultureInfo.DefaultThreadCurrentUICulture = ukrainian;
        CultureInfo.CurrentCulture = ukrainian;
        CultureInfo.CurrentUICulture = ukrainian;

        // The platform finds the modules' entities, handlers and events through the catalog (the host sets it in
        // AddApplication; contexts built by hand in tests need it before).
        ModuleCatalog.Use(ApplicationModules.All);
    }
}
