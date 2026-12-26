using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The readiness while the malware scanner does not answer, or its signatures are old or of an unknown age.
/// </summary>
public sealed class AntivirusHealthCheckTests
{
    [Theory]
    [InlineData(false, false, HealthStatus.Healthy)]
    [InlineData(true, true, HealthStatus.Healthy)]
    [InlineData(true, false, HealthStatus.Degraded)]
    public async Task Only_a_configured_scanner_that_is_silent_makes_the_cabinet_degraded(bool isConfigured, bool answers, HealthStatus expected)
    {
        var check = new AntivirusHealthCheck(new ScriptedFileScanner { IsConfigured = isConfigured, Answers = answers }, Signatures());

        Assert.Equal(expected, (await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken)).Status);
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(8, "older than")]
    [InlineData(null, "does not tell")]
    public async Task Old_signatures_and_those_of_an_unknown_age_degrade_it_each_with_its_reason(int? days, string? reason)
    {
        var signatures = Signatures();
        signatures.Record(new ScannerVersion("ClamAV", days is { } age ? TimeProvider.System.GetUtcNow().AddDays(-age) : null));

        var result = await new AntivirusHealthCheck(new ScriptedFileScanner(), signatures).CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(reason is null ? HealthStatus.Healthy : HealthStatus.Degraded, result.Status);
        Assert.Contains(reason ?? string.Empty, result.Description ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>
    /// What is known of the signatures of a configured scanner nobody asked yet.
    /// </summary>
    /// <returns>The age of the signatures.</returns>
    private static SignatureAge Signatures() => new(Options.Create(new AntivirusOptions { Host = "clamd" }), TimeProvider.System);
}
