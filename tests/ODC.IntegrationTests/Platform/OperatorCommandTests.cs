using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.SharedKernel.Access;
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

        // Without the trail an active organization is restored only when its database is gone (audit DB-04, DB-06), and a
        // new key of the files is given only to an organization that is there (DB-12).
        var withoutTrail = await RunAsync("restore", "fund", Path.GetTempPath(), "--without-trail");
        var fileKey = await RunAsync("rotate-file-key", "nowhere");
        var usage = await RunAsync("restore", "fund", "--without-trail");

        Assert.Equal((1, 1, 2), (withoutTrail.Code, fileKey.Code, usage.Code));
        Assert.StartsWith("FAILED: ", withoutTrail.Error, StringComparison.Ordinal);
        Assert.StartsWith("No organization with the code nowhere", fileKey.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void The_flag_of_a_restore_belongs_to_the_command_not_to_the_host()
    {
        var (command, host) = OperatorCommands.Parse(["restore", "FUND", "folder", "--without-trail", "--take-storage", "--Logs:DatabaseTable=logs"]);

        Assert.Equal(["restore", "FUND", "folder", "--without-trail", "--take-storage"], command ?? []);
        Assert.Equal(["--Logs:DatabaseTable=logs"], host);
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

        // Review R5-W03: what was finished stays; nothing claims the whole command was undone.
        Assert.Equal(OperatorCommands.CancelledMessage, error.ToString().Trim());
        Assert.DoesNotContain("undone", error.ToString(), StringComparison.Ordinal);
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

    [Fact]
    public async Task An_archive_is_shown_with_the_key_of_the_organization_its_name_gives_whatever_code_is_typed()
    {
        // Review R5-W03: an archive of an organization renamed since (a former code typed) was read with the platform's key
        // and ended with a stack trace; the identifier in its name finds the organization in any state.
        var fund = (await app.Services.GetRequiredService<OrganizationRegistry>().FindByCodeAsync("FUND", TestContext.Current.CancellationToken))!;
        var archives = app.Services.GetRequiredService<AuditArchives>();
        Directory.CreateDirectory(archives.Folder);
        var name = $"former-before-20260101-20261208-040000-{fund.Id:N}.jsonl.odc";
        await using (var target = File.Create(Path.Combine(archives.Folder, name)))
        {
            using var writer = EncryptedFile.Write(target, app.Services.GetRequiredService<FileKeys>().Of(fund), AuditArchives.Binding);
            await writer.WriteAsync("{\"action\":\"structure.changed\"}\n"u8.ToArray(), TestContext.Current.CancellationToken);
            await writer.CompleteAsync(TestContext.Current.CancellationToken);
        }

        var shown = await RunAsync("audit-archive", "show", "former", name);

        Assert.Equal(0, shown.Code);
        Assert.Contains("structure.changed", shown.Output, StringComparison.Ordinal);
        Assert.Contains("gives the organization FUND", shown.Error, StringComparison.Ordinal);

        // One that neither key reads is said to be so, with exit code 1 and no stack trace.
        var damaged = $"former-before-20260101-20261208-050000-{fund.Id:N}.jsonl.odc";
        await File.WriteAllBytesAsync(Path.Combine(archives.Folder, damaged), [1, 2, 3], TestContext.Current.CancellationToken);
        var refused = await RunAsync("audit-archive", "show", "FUND", damaged);

        Assert.Equal(1, refused.Code);
        Assert.StartsWith($"Neither the key of the organization FUND nor the platform's reads the archive {damaged} whole", refused.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", refused.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task While_a_restore_of_the_platform_is_unfinished_the_commands_do_nothing()
    {
        // Reviews R5-C06 and R5-D08: a master a cut-off restore left still holds the copy's sign-ins and decisions.
        app.RequireServer();
        var completion = app.Services.GetRequiredService<PlatformRestoreCompletion>();
        await completion.WriteAsync(new PlatformRestoreMarker(Guid.CreateVersion7(), Guid.NewGuid(), DateTimeOffset.UtcNow, "00", null), TestContext.Current.CancellationToken);
        try
        {
            foreach (var command in (string[][])[["backup", "FUND"], ["audit-verify", "FUND"], ["outbox", "dead", "--all"]])
            {
                var refused = await RunAsync(command);

                Assert.Equal((1, string.Empty), (refused.Code, refused.Output));
                Assert.StartsWith("A restore of the platform is not finished", refused.Error, StringComparison.Ordinal);
            }

            Assert.True(completion.IsPending(), "a refused command removed the marker");
        }
        finally
        {
            File.Delete(completion.MarkerFile);
        }

        Assert.Equal(0, (await RunAsync("audit-verify", "FUND")).Code);
    }

    [Fact]
    public async Task Declaring_the_platforms_key_lost_does_nothing_while_the_key_exists()
    {
        // Review R5-Y01: the way out of PlatformKeyMissingException never touches a cabinet whose key is in place.
        var listed = await RunAsync("platform-key", "lost");
        var confirmed = await RunAsync("platform-key", "lost", "--yes");

        Assert.Equal((0, 0), (listed.Code, confirmed.Code));
        Assert.StartsWith("The master database holds the key of the platform's files: nothing is lost", listed.Output, StringComparison.Ordinal);
        Assert.StartsWith("The master database holds the key of the platform's files: nothing is lost", confirmed.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_administrator_is_granted_only_to_an_existing_account_and_only_with_the_confirmation()
    {
        // Audit findings TEN-03 and TEN-04: the way back into a cabinet nobody administers. The platform's administrator of
        // the tests holds the role already, so the confirmed command finds nothing to change on the shared cabinet; what a
        // grant writes is in PlatformAdministratorsTests. That administrator has a password only once activated, which this
        // test does itself: run alone, no other test did it before.
        (await app.Accounts.AdminAsync()).Dispose();
        await using var scope = app.Services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var people = await master.Users.AsNoTracking().Where(static u => u.IsActive && u.PasswordHash != null).Select(static u => new { u.Id, u.Email }).ToListAsync(TestContext.Current.CancellationToken);
        var permissions = scope.ServiceProvider.GetRequiredService<IAccountPermissions>();
        string? administrator = null;
        string? employee = null;
        foreach (var person in people)
        {
            var holds = (await permissions.GetUnionAsync(person.Id, TestContext.Current.CancellationToken)).Contains(Permissions.Administration.AllOrganizations);
            administrator ??= holds ? person.Email : null;
            employee ??= holds ? null : person.Email;
        }

        var unknown = await RunAsync("grant-administrator", "nobody.at.all@odc.local", "--yes");
        var already = await RunAsync("grant-administrator", administrator!, "--yes");
        var asked = await RunAsync("grant-administrator", employee!);

        Assert.Equal(1, unknown.Code);
        Assert.StartsWith("No account has this address", unknown.Error, StringComparison.Ordinal);
        Assert.Equal(0, already.Code);
        Assert.StartsWith("The account is an administrator of the platform already", already.Output, StringComparison.Ordinal);
        Assert.Equal(1, asked.Code);
        Assert.Contains("administrator's role at the root unit of", asked.Output, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed.", asked.Error, StringComparison.Ordinal);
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
