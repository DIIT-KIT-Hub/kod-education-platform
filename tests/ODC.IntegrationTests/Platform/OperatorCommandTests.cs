using ODC.Web.Hosting;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The operator's commands on the running cabinet's services, with their exit codes and what they print: migrating
/// again, a backup of one organization, the refusals (an unknown code, a restore into an active organization) and a
/// cancelled command (a failing one: OrganizationLifecycleTests), the e-mail queue's dead messages.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class OperatorCommandTests(OdcApplication app)
{
    [Fact]
    public async Task Migrating_again_finds_every_database_up_to_date()
    {
        var (code, output, error) = await RunAsync("migrate");

        Assert.Equal((0, "The databases are up to date."), (code, output.Trim()));
        Assert.Empty(error);
    }

    [Fact]
    public async Task An_unknown_code_or_a_restore_into_an_active_organization_is_refused_with_one()
    {
        var backup = await RunAsync("backup", "NOWHERE");
        var rotation = await RunAsync("rotate-passwords", "nowhere");
        var restore = await RunAsync("restore", "fund", Path.GetTempPath());

        Assert.Equal(1, backup.Code);
        Assert.StartsWith("No organization with the code NOWHERE", backup.Error, StringComparison.Ordinal);
        Assert.Equal(1, rotation.Code);
        Assert.Equal(1, restore.Code);
        Assert.StartsWith("FUND: suspend the organization first", restore.Error, StringComparison.Ordinal);
        Assert.Empty(backup.Output + rotation.Output + restore.Output);
    }

    [Fact]
    public async Task A_cancelled_command_ends_with_one_and_says_so()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var output = new StringWriter();
        using var error = new StringWriter();

        var code = await OperatorCommands.RunAsync(app.Services, ["migrate"], output, error, cancelled.Token);

        Assert.Equal(1, code);
        Assert.StartsWith("Cancelled: ", error.ToString(), StringComparison.Ordinal);
        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task The_dead_e_mails_are_listed_and_one_that_is_not_dead_is_neither_brought_back_nor_discarded()
    {
        // Review R4-W02: the counterpart of "outbox" for the e-mail queue, with the same exit codes.
        var unknown = Guid.NewGuid().ToString();

        var dead = await RunAsync("email", "dead");
        var all = await RunAsync("email", "retry", "--all");
        var retry = await RunAsync("email", "retry", unknown);
        var unconfirmed = await RunAsync("email", "discard", unknown);
        var discard = await RunAsync("email", "discard", unknown, "--yes");

        Assert.Equal(0, dead.Code);
        Assert.Empty(dead.Error);
        Assert.DoesNotContain("@", dead.Output, StringComparison.Ordinal);
        Assert.Equal(0, all.Code);
        Assert.Equal((1, $"No dead e-mail {unknown}"), (retry.Code, retry.Error.Trim()));
        Assert.Equal((1, $"No dead e-mail {unknown}"), (unconfirmed.Code, unconfirmed.Error.Trim()));
        Assert.Equal((1, $"No dead e-mail {unknown}"), (discard.Code, discard.Error.Trim()));
        Assert.Empty(retry.Output + unconfirmed.Output + discard.Output);
    }

    [Fact]
    public async Task A_backup_of_one_organization_prints_its_folder()
    {
        Required.SkipWhen(app.PostgresTools is null, "pg_dump and pg_restore were not found: set ODC_TEST_PG_TOOLS.");

        var (code, output, error) = await RunAsync("backup", "fund");

        Assert.Equal(0, code);
        Assert.Empty(error);
        var folder = output.Trim()["FUND: ".Length..];
        Assert.StartsWith("FUND: ", output, StringComparison.Ordinal);
        Assert.True(Directory.Exists(folder), folder);
        Assert.NotEmpty(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories));
    }

    /// <summary>
    /// Runs a command on the services of the running cabinet.
    /// </summary>
    /// <param name="command">The command and its arguments.</param>
    /// <returns>The exit code and what went to the output and the error stream.</returns>
    private async Task<(int Code, string Output, string Error)> RunAsync(params string[] command)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await OperatorCommands.RunAsync(app.Services, command, output, error, TestContext.Current.CancellationToken);
        return (code, output.ToString(), error.ToString());
    }
}
