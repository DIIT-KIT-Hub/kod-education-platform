using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Shared.Signatures;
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
    [InlineData("trust-list", "approve")]
    [InlineData("trust-list", "reject", "ABC")]
    [InlineData("audit-archive", "ORG")]
    [InlineData("audit-archive", "ORG", "01.06.2026")]
    [InlineData("audit-archive", "show", "ORG")]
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

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(true, "false", true)]
    [InlineData(true, "", true)]
    [InlineData(true, "true", false)]
    [InlineData(true, "TRUE", false)]
    [InlineData(false, null, false)]
    [InlineData(false, "false", false)]
    public void A_command_does_not_run_as_root_unless_the_container_says_so(bool privileged, string? allowRoot, bool refused)
    {
        var reason = OperatorCommands.RefuseAccount(privileged, allowRoot);

        Assert.Equal(refused, reason is not null);
        if (refused)
        {
            Assert.Contains("not as root", reason, StringComparison.Ordinal);
            Assert.Contains("ODC_ALLOW_ROOT", reason, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_trust_list_command_shows_the_held_list_and_approves_only_the_reviewed_one()
    {
        var approval = new HeldList();
        await using var services = new ServiceCollection().AddSingleton<ITrustListApproval>(approval).BuildServiceProvider();
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(0, await OperatorCommands.RunAsync(services, ["trust-list"], output, error, TestContext.Current.CancellationToken));
        Assert.Contains("SHA-256 AB12", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("server ocsp.new-ca.example.ua", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("trust-list approve f00d", output.ToString(), StringComparison.Ordinal);

        Assert.Equal(1, await OperatorCommands.RunAsync(services, ["trust-list", "approve", "beef"], output, error, TestContext.Current.CancellationToken));
        Assert.Equal(0, await OperatorCommands.RunAsync(services, ["trust-list", "approve", "f00d"], output, error, TestContext.Current.CancellationToken));
        Assert.Equal(["beef", "f00d"], approval.Asked);

        approval.Pending = null;
        output.GetStringBuilder().Clear();
        Assert.Equal(0, await OperatorCommands.RunAsync(services, ["trust-list"], output, error, TestContext.Current.CancellationToken));
        Assert.StartsWith("No downloaded trust list waits", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A held trust list with one new authority, approved by its tag.
    /// </summary>
    private sealed class HeldList : ITrustListApproval
    {
        /// <summary>
        /// Gets or sets the held list.
        /// </summary>
        public PendingTrustList? Pending { get; set; } = new("f00d", DateTimeOffset.UnixEpoch, [new("CN=Новий ЦСК", "CN=Новий ЦСК", "AB12", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(10))], ["ocsp.new-ca.example.ua"]);

        /// <summary>
        /// Gets the tags the command asked to approve.
        /// </summary>
        public List<string> Asked { get; } = [];

        /// <inheritdoc />
        public Task<PendingTrustList?> GetPendingAsync(CancellationToken cancellationToken) => Task.FromResult(Pending);

        /// <inheritdoc />
        public Task<PendingTrustList?> ApproveAsync(string tag, CancellationToken cancellationToken)
        {
            Asked.Add(tag);
            return Task.FromResult(Pending is { } held && held.Tag == tag ? held : null);
        }
    }
}
