using System.Globalization;
using ODC.Platform.Modules;
using ODC.Web.Composition;
using Xunit.Sdk;
using Xunit.v3;

namespace ODC.Testing.Server;

/// <summary>
/// What every test run begins with, before the tests are even discovered (theories make their data then): Ukrainian, the
/// source language of the interface texts, whatever the machine's language is, and the modules of the cabinet. Every test
/// project names it (<c>tests/TestProject.props</c>).
/// </summary>
public sealed class TestEnvironment : ITestPipelineStartup
{
    /// <inheritdoc />
    public ValueTask StartAsync(IMessageSink diagnosticMessageSink)
    {
        var ukrainian = CultureInfo.GetCultureInfo("uk-UA");
        CultureInfo.DefaultThreadCurrentCulture = ukrainian;
        CultureInfo.DefaultThreadCurrentUICulture = ukrainian;
        CultureInfo.CurrentCulture = ukrainian;
        CultureInfo.CurrentUICulture = ukrainian;

        // The platform finds the modules' entities, handlers and events through the catalog (the host sets it in
        // AddApplication; contexts built by hand in tests need it before).
        ModuleCatalog.Use(ApplicationModules.All);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask StopAsync() => ValueTask.CompletedTask;
}
