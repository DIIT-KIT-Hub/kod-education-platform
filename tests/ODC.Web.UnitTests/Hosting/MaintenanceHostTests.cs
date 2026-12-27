using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// What the host itself answers during a maintenance (ADR 0011): the health, the client's page and the reports of the
/// browsers always, the live connection while the cabinet is read-only, and an unknown address of the API never.
/// </summary>
public sealed class MaintenanceHostTests
{
    [Fact]
    public async Task The_hosts_own_addresses_carry_their_marks()
    {
        await using var pipeline = new RealPipeline();
        var marks = Marks(pipeline);

        foreach (var route in (string[])["/health/live", "/health/ready", "/csp-reports", "/app", "/app/{**path}", "{**path}", "{*path:nonfile}"])
        {
            Assert.Equal(MaintenanceReach.Always, Assert.Single(marks[route].Distinct()));
        }

        Assert.Equal(MaintenanceReach.ReadOnly, Assert.Single(marks["/api/v1/live"].Distinct()));
        Assert.Equal(MaintenanceReach.ReadOnly, Assert.Single(marks["/api/v1/live/negotiate"].Distinct()));
        Assert.Null(Assert.Single(marks["/api/{**path}"].Distinct()));
    }

    [Theory]
    [InlineData(ProcessRole.Worker)]
    [InlineData(ProcessRole.Auth)]
    public async Task Every_process_tells_its_health(ProcessRole role)
    {
        await using var pipeline = new RealPipeline(new Dictionary<string, string?>(StringComparer.Ordinal) { [ProcessRoles.SettingKey] = role.ToString() });
        var marks = Marks(pipeline);

        Assert.Equal(MaintenanceReach.Always, Assert.Single(marks["/health/live"].Distinct()));
        Assert.Equal(MaintenanceReach.Always, Assert.Single(marks["/health/ready"].Distinct()));
    }

    /// <summary>
    /// The marks of a host's addresses.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <returns>The reach of every endpoint by its route; none for an unmarked one.</returns>
    private static ILookup<string, MaintenanceReach?> Marks(RealPipeline pipeline)
        => pipeline.Endpoints().ToLookup(
            static e => e.RoutePattern.RawText!,
            static e => e.Metadata.GetMetadata<DuringMaintenanceAttribute>()?.Reach,
            StringComparer.Ordinal);
}
