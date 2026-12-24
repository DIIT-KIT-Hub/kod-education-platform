using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

public sealed class JwtKeyHealthCheckTests
{
    [Fact]
    public async Task Hardware_that_stopped_signing_makes_the_cabinet_degraded()
    {
        SoftwareKeyStore.SkipWithoutSupport();
        using var store = new SoftwareKeyStore();
        using var folder = new TemporaryFolder();
        var clock = new FakeTimeProvider();
        var key = NewKey(folder, new JwtOptions { HardwareKey = store.Create("P-256") });
        var check = new JwtKeyHealthCheck(key, clock);

        Assert.Equal(HealthStatus.Healthy, await StatusAsync(check));

        // A disposed key stands for hardware that is gone; the former answer is kept for a minute.
        key.Dispose();
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(check));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(check));
    }

    [Fact]
    public async Task A_key_in_memory_is_always_ready()
    {
        using var folder = new TemporaryFolder();
        using var key = NewKey(folder, new JwtOptions());

        Assert.Equal(HealthStatus.Healthy, await StatusAsync(new JwtKeyHealthCheck(key, new FakeTimeProvider())));
    }

    /// <summary>
    /// Asks the check.
    /// </summary>
    /// <param name="check">The check.</param>
    /// <returns>Its answer.</returns>
    private static async Task<HealthStatus> StatusAsync(JwtKeyHealthCheck check)
        => (await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken)).Status;

    /// <summary>
    /// Creates the key of a server.
    /// </summary>
    /// <param name="folder">The content root.</param>
    /// <param name="options">The token options.</param>
    /// <returns>The key.</returns>
    private static JwtSigningKey NewKey(TemporaryFolder folder, JwtOptions options)
        => new(Options.Create(options), folder.Environment, new EphemeralDataProtectionProvider(), NullLogger<JwtSigningKey>.Instance);
}
