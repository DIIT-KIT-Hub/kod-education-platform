namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The samples of <c>deploy/</c>: an operator's command (<c>odc-command</c>) runs as isolated as the service
/// (<c>odc.service</c>, whose exposure CI measures with systemd-analyze, which cannot read the script; review OPS-N1).
/// </summary>
public sealed class DeploymentSamplesTests
{
    /// <summary>
    /// The directives of the service a command has otherwise or not at all, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> Different = new(StringComparer.Ordinal)
    {
        ["Type"] = "a transient unit of systemd-run",
        ["User"] = "--uid",
        ["Group"] = "--gid",
        ["WorkingDirectory"] = "--working-directory",
        ["ExecStart"] = "the command itself",
        ["Environment"] = "--setenv",
        ["LoadCredentialEncrypted"] = "every file of the folder",
        ["Restart"] = "a command is not repeated",
        ["RestartSec"] = "a command is not repeated",
        ["RestartPreventExitStatus"] = "a command is not repeated",
        ["TimeoutStopSec"] = "systemd's own",
        ["ProtectHome"] = "read-only: a backup to restore may lie there",
        ["MemoryHigh"] = "a restore ended half way is worse than a slow machine",
        ["MemoryMax"] = "a restore ended half way is worse than a slow machine",
    };

    [Fact]
    public void A_command_of_the_operator_runs_as_isolated_as_the_service()
    {
        var folder = Path.Combine(ServerAssemblies.RepositoryRoot(), "deploy");
        var command = File.ReadAllText(Path.Combine(folder, "odc-command"));
        var directives = File.ReadAllLines(Path.Combine(folder, "odc.service"))
            .SkipWhile(static line => line != "[Service]")
            .Skip(1)
            .TakeWhile(static line => !line.StartsWith('['))
            .Where(static line => line.Length > 0 && !line.StartsWith('#'))
            .Where(static line => !Different.ContainsKey(line.Split('=', 2)[0]))
            .ToList();

        Assert.Contains("RestrictNamespaces=true", directives);
        Assert.All(directives, directive => Assert.True(
            command.Contains($"--property={directive} ", StringComparison.Ordinal) || command.Contains($"\"--property={directive}\" ", StringComparison.Ordinal),
            $"odc-command lacks {directive}"));
        Assert.Contains("--property=ProtectHome=read-only ", command, StringComparison.Ordinal);
    }
}
