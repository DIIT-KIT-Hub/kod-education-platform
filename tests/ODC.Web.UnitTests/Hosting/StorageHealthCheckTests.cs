using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

public sealed class StorageHealthCheckTests
{
    [Theory]
    [InlineData(false, HealthStatus.Healthy)]
    [InlineData(true, HealthStatus.Degraded)]
    public async Task A_disk_almost_full_makes_the_cabinet_degraded(bool isLow, HealthStatus expected)
    {
        var check = new StorageHealthCheck(new TwoOrganizations.ScriptedStorageSpace { IsLow = isLow });

        Assert.Equal(expected, (await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken)).Status);
    }
}
