using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The readiness while the malware scanner does not answer.
/// </summary>
public sealed class AntivirusHealthCheckTests
{
    [Theory]
    [InlineData(false, false, HealthStatus.Healthy)]
    [InlineData(true, true, HealthStatus.Healthy)]
    [InlineData(true, false, HealthStatus.Degraded)]
    public async Task Only_a_configured_scanner_that_is_silent_makes_the_cabinet_degraded(bool isConfigured, bool answers, HealthStatus expected)
    {
        var check = new AntivirusHealthCheck(new ScriptedFileScanner { IsConfigured = isConfigured, Answers = answers });

        Assert.Equal(expected, (await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken)).Status);
    }
}
