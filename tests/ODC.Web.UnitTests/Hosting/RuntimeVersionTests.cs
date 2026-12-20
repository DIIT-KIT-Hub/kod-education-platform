using System.Text.Json;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The runtime the server starts on (review R7-V03): outside Development an older runtime than the minimum — of .NET or
/// of ASP.NET Core — stops the start, in Development it is a warning, and the setting only raises the minimum.
/// </summary>
public sealed class RuntimeVersionTests
{
    [Theory]
    [InlineData("11.0.1", "11.0.1", null, false)]
    [InlineData("11.0.2", "11.0.3", null, false)]
    [InlineData("12.0.0", "12.0.0", null, false)]
    [InlineData("11.0.0", "11.0.1", null, true)]
    [InlineData("11.0.1", "11.0.0", null, true)]
    [InlineData("10.0.15", "10.0.15", null, true)]
    [InlineData("11.0.1", "11.0.1", "11.0.2", true)]
    [InlineData("11.0.2", "11.0.2", "11.0.2", false)]
    [InlineData("11.0.1", "11.0.1", "11.0.0", false)]
    [InlineData("11.0.0", "11.0.0", "10.0.0", true)]
    public void A_runtime_older_than_the_minimum_stops_a_start_outside_development(string runtime, string aspNetCore, string? configured, bool refused)
    {
        var (refusal, _) = RuntimeVersion.Judge(Version.Parse(runtime), Version.Parse(aspNetCore), configured, development: false);

        Assert.Equal(refused, refusal is not null);
        if (refusal is not null)
        {
            Assert.Contains("security fixes", refusal, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_constant_minimum_is_the_runtime_with_the_fixes_and_a_revision_or_a_missing_build_changes_nothing()
    {
        Assert.Equal(new Version(11, 0, 1), RuntimeVersion.Minimum);
        Assert.Null(RuntimeVersion.Judge(new Version(11, 0, 1, 7), null, null, development: false).Refusal);
        Assert.NotNull(RuntimeVersion.Judge(new Version(11, 0), null, null, development: false).Refusal);
    }

    [Fact]
    public void Each_outdated_framework_is_named()
    {
        var refusal = RuntimeVersion.Judge(new Version(11, 0, 0), new Version(11, 0, 0), null, development: false).Refusal;

        Assert.NotNull(refusal);
        Assert.Contains("Microsoft.NETCore.App 11.0.0", refusal, StringComparison.Ordinal);
        Assert.Contains("Microsoft.AspNetCore.App 11.0.0", refusal, StringComparison.Ordinal);
        Assert.Contains("11.0.1", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void In_development_an_old_runtime_is_only_a_warning()
    {
        var (refusal, warning) = RuntimeVersion.Judge(new Version(11, 0, 0), new Version(11, 0, 0), null, development: true);

        Assert.Null(refusal);
        Assert.NotNull(warning);
        Assert.Contains("Development", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void The_setting_only_raises_the_minimum_and_one_that_is_no_version_stops_the_start()
    {
        var (lowered, note) = RuntimeVersion.Judge(new Version(11, 0, 1), new Version(11, 0, 1), "11.0.0", development: false);
        Assert.Null(lowered);
        Assert.NotNull(note);
        Assert.Contains("ignored", note, StringComparison.Ordinal);

        var (raised, _) = RuntimeVersion.Judge(new Version(11, 0, 1), new Version(11, 0, 1), " 11.0.5 ", development: true);
        Assert.Null(raised);
        Assert.NotNull(RuntimeVersion.Judge(new Version(11, 0, 1), new Version(11, 0, 1), "11.0.5", development: false).Refusal);

        foreach (var development in new[] { false, true })
        {
            var (refusal, _) = RuntimeVersion.Judge(new Version(12, 0, 0), new Version(12, 0, 0), "latest", development);
            Assert.NotNull(refusal);
            Assert.Contains(RuntimeVersion.MinimumSetting, refusal, StringComparison.Ordinal);
        }

        Assert.Null(RuntimeVersion.Judge(new Version(11, 0, 1), null, "   ", development: false).Refusal);
    }

    [Theory]
    [InlineData("11.0.1+3f2a0b9c", "11.0.1")]
    [InlineData("11.0.0-rc.2.25502.107+abc", "11.0.0")]
    [InlineData("11.0.2", "11.0.2")]
    [InlineData("11.0", "11.0.0")]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("eleven", null)]
    public void The_version_of_ASP_NET_Core_is_read_from_its_informational_version(string? informational, string? expected)
        => Assert.Equal(expected is null ? null : Version.Parse(expected), RuntimeVersion.FromInformational(informational));

    [Fact]
    public void The_running_framework_versions_can_be_read()
    {
        Assert.NotNull(RuntimeVersion.AspNetCoreVersion());
        Assert.Equal(11, RuntimeVersion.AspNetCoreVersion()!.Major);
    }

    [Fact]
    public void The_build_server_gates_the_runtime_at_the_minimum_the_host_refuses_below()
    {
        // Review R7-W08: CI's runtime gate (.github/dotnet/runtime-gate.mjs, in the server and the end-to-end jobs) names
        // the minimum by hand; it must be the host's own, or a raised minimum would leave CI testing on a runtime the host
        // refuses (or the gate refusing one the host runs on). The SDK global.json pins brings a runtime of its band.
        var root = ServerAssemblies.RepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        const string Gate = "runtime-gate.mjs ";
        var gates = workflow.Split('\n')
            .Where(static line => line.Contains(Gate, StringComparison.Ordinal))
            .Select(static line => line[(line.IndexOf(Gate, StringComparison.Ordinal) + Gate.Length)..].Trim())
            .ToList();

        Assert.True(gates.Count >= 2, "The server and the end-to-end jobs both gate the runtime.");
        Assert.All(gates, version => Assert.Equal(RuntimeVersion.Minimum.ToString(3), version));

        using var sdk = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "global.json")));
        var pinned = Version.Parse(sdk.RootElement.GetProperty("sdk").GetProperty("version").GetString()!);
        Assert.Equal((RuntimeVersion.Minimum.Major, RuntimeVersion.Minimum.Minor), (pinned.Major, pinned.Minor));
    }
}
