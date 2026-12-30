using System.Runtime.InteropServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The operator's command line: the command and its own arguments are split from the host's settings, and wrong
/// arguments stop with the usage before anything is done. The commands themselves run in the integration tests.
/// </summary>
public sealed class OperatorCommandTests
{
    [Fact]
    public void The_copy_of_the_files_takes_its_options()
    {
        var (command, settings) = OperatorCommands.Parse(["storage", "copy", "--to", "s3", "--verify", "--Logs:File=false"]);

        Assert.Equal(["storage", "copy", "--to", "s3", "--verify"], command!);
        Assert.Equal(["--Logs:File=false"], settings);
    }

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

        // The confirmation of a discard is the command's own (review R4-Q06), not a setting of the host.
        var (discard, rest) = OperatorCommands.Parse(["outbox", "discard", "platform", "0193a1b2-0000-7000-8000-000000000001", "--yes", "--Logging:LogLevel:Default=Warning"]);
        Assert.Equal(["outbox", "discard", "platform", "0193a1b2-0000-7000-8000-000000000001", "--yes"], discard!);
        Assert.Equal(["--Logging:LogLevel:Default=Warning"], rest);

        // The same for the e-mail queue (review R4-W02).
        var (email, others) = OperatorCommands.Parse(["email", "discard", "0193a1b2-0000-7000-8000-000000000001", "--yes", "--urls=https://+:7180"]);
        Assert.Equal(["email", "discard", "0193a1b2-0000-7000-8000-000000000001", "--yes"], email!);
        Assert.Equal(["--urls=https://+:7180"], others);
    }

    [Fact]
    public void The_maintenance_keeps_its_options_with_their_values_and_leaves_the_settings_to_the_host()
    {
        string[] own = ["maintenance", "on", "full", "--from", "2026-12-28 22:00", "--for", "90", "--auto-end", "--message-uk", "--- Оновлення ---"];

        var (command, settings) = OperatorCommands.Parse([.. own, "--Logging:LogLevel:Default=Warning"]);

        Assert.Equal(own, command!);
        Assert.Equal(["--Logging:LogLevel:Default=Warning"], settings);
    }

    [Fact]
    public void The_maintenance_reads_its_times_as_kyiv_time()
    {
        var now = new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero);

        var planned = MaintenanceOrder.Read(["maintenance", "ON", "read-only", "--from", "2026-12-28 22:00", "--announce-from", "2026-07-02 08:00", "--for", "90", "--message-en", "Soon"], now);
        var atOnce = MaintenanceOrder.Read(["maintenance", "on", "full", "--auto-end"], now);
        var moved = MaintenanceOrder.Read(["maintenance", "until", "2026-07-01 13:30"], now);

        // Kyiv is two hours ahead of UTC in winter and three in summer.
        Assert.Equal(
            new MaintenancePlan(
                MaintenanceMode.ReadOnly,
                new DateTimeOffset(2026, 12, 28, 20, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 28, 21, 30, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 7, 2, 5, 0, 0, TimeSpan.Zero),
                EndsAutomatically: false,
                MessageUk: null,
                MessageEn: "Soon"),
            planned!.Plan);
        Assert.Equal(new MaintenancePlan(MaintenanceMode.Full, null, now.AddHours(1), null, true, null, null), atOnce!.Plan);
        Assert.Equal(new DateTimeOffset(2026, 7, 1, 10, 30, 0, TimeSpan.Zero), moved!.EndsAt);
        Assert.Equal("2026-07-01 13:30", MaintenanceOrder.Write(moved.EndsAt!.Value));
    }

    [Theory]
    [InlineData]
    [InlineData("migrate", "ORG")]
    [InlineData("backup")]
    [InlineData("backup", "ORG", "FUND")]
    [InlineData("restore", "ORG")]
    [InlineData("restore", "--all", "/var/backups/x")]
    [InlineData("restore", "ORG", "/var/backups/x", "--force")]
    [InlineData("restore", "ORG", "/var/backups/x", "--take-storage", "--take-storage")]
    [InlineData("restore", "platform", "--take-storage")]
    [InlineData("restore", "platform", "/var/backups/x", "--without-trail")]
    [InlineData("rotate-passwords")]
    [InlineData("trust-list", "approve")]
    [InlineData("trust-list", "reject", "ABC")]
    [InlineData("audit-archive", "ORG")]
    [InlineData("audit-archive", "ORG", "01.06.2026")]
    [InlineData("audit-archive", "show", "ORG")]
    [InlineData("audit-verify")]
    [InlineData("audit-verify", "ORG", "extra")]
    [InlineData("audit-verify", "accept", "ORG")]
    [InlineData("audit-verify", "accept", "--all", "--yes")]
    [InlineData("audit-verify", "accept", "ORG", "--force")]
    [InlineData("vacuum", "ORG")]
    [InlineData("outbox")]
    [InlineData("outbox", "dead")]
    [InlineData("outbox", "dead", "ORG", "extra")]
    [InlineData("outbox", "retry", "ORG")]
    [InlineData("outbox", "retry", "ORG", "not-an-identifier")]
    [InlineData("outbox", "retry", "--all", "--all")]
    [InlineData("outbox", "discard", "ORG", "--all", "--yes")]
    [InlineData("outbox", "discard", "--all", "0193a1b2-0000-7000-8000-000000000001", "--yes")]
    [InlineData("outbox", "discard", "ORG", "0193a1b2-0000-7000-8000-000000000001", "--force")]
    [InlineData("outbox", "replay", "ORG", "--all")]
    [InlineData("email")]
    [InlineData("email", "dead", "platform")]
    [InlineData("email", "resume", "--all")]
    [InlineData("email", "retry")]
    [InlineData("email", "retry", "not-an-identifier")]
    [InlineData("email", "retry", "0193a1b2-0000-7000-8000-000000000001", "--yes")]
    [InlineData("email", "discard", "--all", "--yes")]
    [InlineData("email", "discard", "0193a1b2-0000-7000-8000-000000000001", "--force")]
    [InlineData("email", "replay", "--all")]
    [InlineData("platform-key")]
    [InlineData("platform-key", "found")]
    [InlineData("platform-key", "lost", "--force")]
    [InlineData("platform-key", "lost", "--yes", "--yes")]
    [InlineData("grant-administrator")]
    [InlineData("grant-administrator", "--yes")]
    [InlineData("grant-administrator", "--all", "--yes")]
    [InlineData("grant-administrator", "ivan@example.com", "--force")]
    [InlineData("grant-administrator", "ivan@example.com", "--yes", "--yes")]
    [InlineData("maintenance")]
    [InlineData("maintenance", "status", "now")]
    [InlineData("maintenance", "off", "now")]
    [InlineData("maintenance", "until")]
    [InlineData("maintenance", "until", "28.12.2026 22:00")]
    [InlineData("maintenance", "until", "2026-03-29 03:30")]
    [InlineData("maintenance", "on")]
    [InlineData("maintenance", "on", "closed")]
    [InlineData("maintenance", "on", "full", "--from")]
    [InlineData("maintenance", "on", "full", "--from", "22:00")]
    [InlineData("maintenance", "on", "full", "--for", "0")]
    [InlineData("maintenance", "on", "full", "--for", "1.5")]
    [InlineData("maintenance", "on", "full", "--for", "30", "--for", "40")]
    [InlineData("maintenance", "on", "full", "--for", "30", "--until", "2026-12-28 23:00")]
    [InlineData("maintenance", "on", "full", "--auto-end", "yes")]
    [InlineData("maintenance", "on", "full", "--force")]
    public async Task Wrong_arguments_print_the_usage_and_exit_with_two(params string[] command)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        using var output = new StringWriter();
        using var error = new StringWriter();

        var code = await OperatorCommands.RunAsync(services, command, output, error, TestContext.Current.CancellationToken);

        Assert.Equal(2, code);
        Assert.StartsWith("Usage: migrate | backup CODE|platform|--all", error.ToString(), StringComparison.Ordinal);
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
    public void The_start_and_the_commands_do_not_run_as_another_account_than_the_owner_of_the_data_folders()
    {
        (string, uint?)[] folders = [("/opt/odc/App_Data", 998), ("/var/lib/odc/storage", 998), ("/var/backups/odc", null)];

        Assert.Null(DataFolders.RefuseOwner(folders, 998, null));
        Assert.Null(DataFolders.RefuseOwner([("/opt/odc/App_Data", null)], 1000, null));
        Assert.Null(DataFolders.RefuseOwner(folders, null, null));

        // Another non-root account (an administrator's own) and root alike.
        foreach (var account in new uint[] { 1000, 0 })
        {
            var reason = DataFolders.RefuseOwner(folders, account, null);
            Assert.NotNull(reason);
            Assert.Contains("/opt/odc/App_Data (uid 998)", reason, StringComparison.Ordinal);
            Assert.DoesNotContain("/var/backups/odc", reason, StringComparison.Ordinal);
            Assert.Contains(DataFolders.AllowVariable, reason, StringComparison.Ordinal);
        }

        Assert.NotNull(DataFolders.RefuseOwner([("/opt/odc/App_Data", 998), ("/var/log/odc", 1000)], 998, "false"));
        Assert.Null(DataFolders.RefuseOwner(folders, 1000, "TRUE"));
    }

    [Fact]
    public void The_data_folders_are_the_application_data_the_private_files_the_backups_and_the_log()
    {
        using var folder = new TemporaryFolder();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Storage:PrivateRoot"] = "/srv/odc/storage",
            ["Organizations:BackupRoot"] = "backups",
            ["Logs:FilePath"] = "App_Data/logs/odc-.log",
        }).Build();
        using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton<IHostEnvironment>(folder.Environment)
            .Configure<ODC.Platform.Infrastructure.Files.StorageOptions>(configuration.GetSection("Storage"))
            .Configure<ODC.Platform.Infrastructure.Tenancy.Databases.OrganizationOptions>(configuration.GetSection("Organizations"))
            .BuildServiceProvider();

        var folders = DataFolders.Of(services);

        Assert.Equal(
            [Path.Combine(folder.Path, "App_Data"), Path.GetFullPath("/srv/odc/storage"), Path.Combine(folder.Path, "backups"), Path.Combine(folder.Path, "App_Data", "logs")],
            folders);
    }

    [Fact]
    public void On_unix_a_folder_this_process_created_is_its_own()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no owner of a folder in this sense: it is not checked.");
        using var folder = new TemporaryFolder();

        var account = DataFolders.CurrentAccount();

        Assert.NotNull(account);
        Assert.Equal(account, DataFolders.OwnerOf(folder.Path));
        Assert.Null(DataFolders.OwnerOf(Path.Combine(folder.Path, "missing")));
        Assert.Null(DataFolders.RefuseOwner([(folder.Path, DataFolders.OwnerOf(folder.Path))], account, null));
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

    [Fact]
    public async Task A_cancelled_command_says_that_what_was_finished_stays()
    {
        // Review R5-W03: "what the command began was undone" was not true of a command over several organizations.
        await using var services = new ServiceCollection().AddSingleton<ITrustListApproval>(new HeldList()).BuildServiceProvider();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(1, await OperatorCommands.RunAsync(services, ["trust-list"], output, error, cancelled.Token));
        Assert.Equal(OperatorCommands.CancelledMessage, error.ToString().Trim());
        Assert.StartsWith("Stopped. What was finished before stays", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("undone", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PosixSignal.SIGTERM)]
    [InlineData(PosixSignal.SIGHUP)]
    [InlineData(PosixSignal.SIGQUIT)]
    public void The_first_stopping_signal_cancels_the_command_and_a_second_ends_the_process(PosixSignal signal)
    {
        // Review R5-N08: systemctl stop, a closed terminal or a quit key ended a restore between its two swaps.
        using var stop = new CancellationTokenSource();
        using var error = new StringWriter();
        var first = new PosixSignalContext(signal);
        var second = new PosixSignalContext(signal);

        OperatorCommands.Stop(stop, first, error);
        OperatorCommands.Stop(stop, second, error);

        Assert.True(stop.IsCancellationRequested);
        Assert.True(first.Cancel);
        Assert.False(second.Cancel);
        Assert.Contains($"Stopping on {signal}", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_terminal_that_is_gone_neither_keeps_a_command_running_nor_changes_its_exit_code()
    {
        // Review R4-Z05 = R5-Z04: SIGHUP says that the terminal closed, so the notice failed with EIO in the signal's handler
        // before the cancellation, and that ended the process in the middle of a step.
        using var stop = new CancellationTokenSource();
        await using var closed = new ClosedTerminal(() => Assert.True(stop.IsCancellationRequested));
        var signal = new PosixSignalContext(PosixSignal.SIGHUP);

        OperatorCommands.Stop(stop, signal, closed);

        Assert.True(stop.IsCancellationRequested);
        Assert.True(signal.Cancel);
        Assert.Equal(1, closed.Writes);

        // The cancelled command, and one that failed, end with their exit code though nobody reads why.
        await using var services = new ServiceCollection().AddSingleton<ITrustListApproval>(new HeldList()).BuildServiceProvider();
        Assert.Equal(1, await OperatorCommands.RunAsync(services, ["trust-list"], TextWriter.Null, closed, stop.Token));
        await using var empty = new ServiceCollection().AddLogging().BuildServiceProvider();
        Assert.Equal(1, await OperatorCommands.RunAsync(empty, ["trust-list"], TextWriter.Null, closed, TestContext.Current.CancellationToken));
        Assert.Equal(3, closed.Writes);
    }

    [Fact]
    public async Task A_command_with_wrong_settings_names_them_instead_of_failing_with_a_stack_trace()
    {
        // Review R4-W05.
        using var error = new StringWriter();
        var services = new ServiceCollection();
        services.AddOptions<HostOptions>().Validate(static _ => false, "Email:SiteUrl must be an https address.").ValidateOnStart();
        services.AddOptions<ConsoleLifetimeOptions>().Validate(static _ => false, "Seed:DemoData must be off.").ValidateOnStart();
        await using var provider = services.BuildServiceProvider();

        Assert.False(await OperatorCommands.CheckSettingsAsync(provider, error, TestContext.Current.CancellationToken));

        Assert.StartsWith("The settings do not allow the command to run:", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("\n  Email:SiteUrl must be an https address.", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("\n  Seed:DemoData must be off.", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", error.ToString(), StringComparison.Ordinal);

        error.GetStringBuilder().Clear();
        await using var right = new ServiceCollection().BuildServiceProvider();
        Assert.True(await OperatorCommands.CheckSettingsAsync(right, error, TestContext.Current.CancellationToken));
        Assert.Empty(error.ToString());
    }

    [Fact]
    public void The_stopping_signals_are_registered_for_the_command_and_given_back()
    {
        using var stop = new CancellationTokenSource();
        using var registrations = OperatorCommands.CancelOnSignals(stop, TextWriter.Null);

        Assert.False(stop.IsCancellationRequested);
        Assert.Equal(["--yes"], OperatorCommands.Parse(["platform-key", "lost", "--yes"]).Command![2..]);
    }

    /// <summary>
    /// The error stream of a terminal that closed: every write fails like <c>EIO</c>.
    /// </summary>
    /// <param name="writing">Runs at the first write.</param>
    private sealed class ClosedTerminal(Action writing) : TextWriter
    {
        /// <summary>
        /// Gets how many writes were tried.
        /// </summary>
        public int Writes { get; private set; }

        /// <inheritdoc />
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        /// <inheritdoc />
        public override void WriteLine(string? value)
        {
            Writes++;
            writing();
            throw new IOException("Input/output error");
        }

        /// <inheritdoc />
        public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
        {
            Writes++;
            throw new IOException("Input/output error");
        }
    }

    /// <summary>
    /// A held trust list with one new authority, approved by its tag.
    /// </summary>
    private sealed class HeldList : ITrustListApproval
    {
        /// <summary>
        /// Gets or sets the held list.
        /// </summary>
        public PendingTrustListDto? Pending { get; set; } = new("f00d", DateTimeOffset.UnixEpoch, [new("CN=Новий ЦСК", "CN=Новий ЦСК", "AB12", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(10))], ["ocsp.new-ca.example.ua"]);

        /// <summary>
        /// Gets the tags the command asked to approve.
        /// </summary>
        public List<string> Asked { get; } = [];

        /// <inheritdoc />
        public Task<PendingTrustListDto?> GetPendingAsync(CancellationToken cancellationToken)
        {
            // Like the real store, a cancelled command reads nothing.
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Pending);
        }

        /// <inheritdoc />
        public Task<PendingTrustListDto?> ApproveAsync(string tag, CancellationToken cancellationToken)
        {
            Asked.Add(tag);
            return Task.FromResult(Pending is { } held && held.Tag == tag ? held : null);
        }
    }
}
