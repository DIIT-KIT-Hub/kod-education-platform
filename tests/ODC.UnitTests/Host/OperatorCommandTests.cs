using Microsoft.Extensions.DependencyInjection;
using ODC.Web.Hosting;

namespace ODC.UnitTests.Host;

/// <summary>
/// The operator's command line: the command and its own arguments are split from the host's settings, and wrong
/// arguments stop with the usage before anything is done. The commands themselves run in the integration tests.
/// </summary>
public sealed class OperatorCommandTests
{
    [Fact]
    public void Without_a_known_command_every_argument_goes_to_the_host()
    {
        var (nothing, empty) = OperatorCommands.Parse([]);
        var (serve, settings) = OperatorCommands.Parse(["--urls=https://+:7180"]);

        Assert.Null(nothing);
        Assert.Empty(empty);
        Assert.Null(serve);
        Assert.Equal(["--urls=https://+:7180"], settings);
        Assert.Null(OperatorCommands.Parse(["serve", "ORG"]).Command);
    }

    [Fact]
    public void A_command_keeps_its_own_arguments_and_leaves_the_settings_to_the_host()
    {
        var (backup, settings) = OperatorCommands.Parse(["BACKUP", "--all", "--Organizations:BackupRoot=/var/backups", "--Logging:LogLevel:Default=Warning"]);
        var (restore, none) = OperatorCommands.Parse(["restore", "FUND", "/var/backups/fund-20261205"]);

        Assert.Equal(["BACKUP", "--all"], backup!);
        Assert.Equal(["--Organizations:BackupRoot=/var/backups", "--Logging:LogLevel:Default=Warning"], settings);
        Assert.Equal(["restore", "FUND", "/var/backups/fund-20261205"], restore!);
        Assert.Empty(none);
    }

    [Theory]
    [InlineData]
    [InlineData("migrate", "ORG")]
    [InlineData("backup")]
    [InlineData("backup", "ORG", "FUND")]
    [InlineData("restore", "ORG")]
    [InlineData("restore", "--all", "/var/backups/x")]
    [InlineData("rotate-passwords")]
    [InlineData("vacuum", "ORG")]
    public async Task Wrong_arguments_print_the_usage_and_exit_with_two(params string[] command)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        using var output = new StringWriter();
        using var error = new StringWriter();

        var code = await OperatorCommands.RunAsync(services, command, output, error, TestContext.Current.CancellationToken);

        Assert.Equal(2, code);
        Assert.StartsWith("Usage: migrate | backup CODE|--all", error.ToString(), StringComparison.Ordinal);
        Assert.Empty(output.ToString());
    }
}
