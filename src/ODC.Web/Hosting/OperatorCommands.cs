using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Signatures;

namespace ODC.Web.Hosting;

/// <summary>
/// The operator's commands: the application started with a command does that work with its usual settings and stops,
/// without serving requests.
/// <list type="bullet">
/// <item><c>migrate</c>: migrates the master and every organization's database and seeds (what every start does).</item>
/// <item><c>backup CODE|--all</c>: an encrypted backup of an organization (its database and files) into
/// <c>Organizations:BackupRoot</c>.</item>
/// <item><c>restore CODE FOLDER</c>: replaces an organization's database and files with its backup.</item>
/// <item><c>rotate-passwords CODE|--all</c>: new random passwords of an organization's database roles.</item>
/// <item><c>trust-list</c>: the downloaded trust list held for the operator's approval, with the new CA certificates it
/// brings; <c>trust-list approve TAG</c> makes it current (review R3-N01).</item>
/// <item><c>audit-archive FILE</c>: writes the kept audit trail of a deleted organization (the file the audit entry
/// of its deletion names) to the output, one JSON entry per line (review I8.4).</item>
/// </list>
/// </summary>
internal static class OperatorCommands
{
    /// <summary>
    /// The commands.
    /// </summary>
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase) { "migrate", "backup", "restore", "rotate-passwords", "trust-list", "audit-archive" };

    /// <summary>
    /// Splits the command (and its own arguments) from the host's settings (<c>--key=value</c>).
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <returns>The command with its arguments (null: serve requests) and the host's arguments.</returns>
    public static (string[]? Command, string[] HostArguments) Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || !Names.Contains(args[0]))
        {
            return (null, args);
        }

        var command = args.TakeWhile(static a => !a.StartsWith("--", StringComparison.Ordinal) || a == "--all").ToArray();
        return (command, args[command.Length..]);
    }

    /// <summary>
    /// Runs a command.
    /// </summary>
    /// <param name="root">The services of the application (built, not started).</param>
    /// <param name="command">The command and its arguments.</param>
    /// <param name="output">Where the results go (the console).</param>
    /// <param name="error">Where the failures go (the console's error stream).</param>
    /// <param name="cancellationToken">The cancellation token (the application stopping).</param>
    /// <returns>The exit code: 0 done, 1 failed (an unknown code, an organization that is not suspended, a failure of one
    /// of them), 2 wrong arguments.</returns>
    public static async Task<int> RunAsync(IServiceProvider root, string[] command, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        switch (command.Length > 0 ? command[0].ToLowerInvariant() : string.Empty)
        {
            case "migrate" when command.Length == 1:
                await services.GetRequiredService<DatabaseInitializer>().InitializeAsync(cancellationToken);
                await output.WriteLineAsync("The databases are up to date.".AsMemory(), cancellationToken);
                return 0;

            case "backup" when command.Length == 2:
                {
                    if (await ChooseOrganizationsAsync(services, command[1], cancellationToken) is not { } organizations)
                    {
                        return await ReportUnknownAsync(error, command[1]);
                    }

                    return await RunForEachAsync(organizations, error, async organization =>
                    {
                        var folder = await services.GetRequiredService<OrganizationBackups>().BackupAsync(organization, cancellationToken);
                        await output.WriteLineAsync($"{organization.Code}: {folder}");
                    });
                }

            case "restore" when command.Length == 3 && command[1] != "--all":
                {
                    if (await ChooseOrganizationsAsync(services, command[1], cancellationToken) is not [var organization])
                    {
                        return await ReportUnknownAsync(error, command[1]);
                    }

                    if (organization.State != OrganizationState.Suspended)
                    {
                        await error.WriteLineAsync($"{organization.Code}: suspend the organization first (Administration → Organizations); a backup is restored only into a suspended one.".AsMemory(), cancellationToken);
                        return 1;
                    }

                    var manifest = await services.GetRequiredService<OrganizationBackups>().RestoreAsync(organization, command[2], cancellationToken);
                    await output.WriteLineAsync($"{organization.Code}: restored the backup of {manifest.CreatedAt:u} (an older one was migrated to the current schema). Resume the organization in the administration; other servers of the cabinet must restart (they keep the old database's type identifiers).".AsMemory(), cancellationToken);
                    return 0;
                }

            case "rotate-passwords" when command.Length == 2:
                {
                    if (await ChooseOrganizationsAsync(services, command[1], cancellationToken) is not { } organizations)
                    {
                        return await ReportUnknownAsync(error, command[1]);
                    }

                    return await RunForEachAsync(organizations, error, async organization =>
                    {
                        await using var own = services.CreateAsyncScope();
                        var rotated = await own.ServiceProvider.GetRequiredService<OrganizationProvisioning>().RotatePasswordsAsync(organization.Id, cancellationToken);
                        if (!rotated.IsSuccess)
                        {
                            throw new InvalidOperationException(rotated.Error.Message);
                        }

                        await output.WriteLineAsync($"{organization.Code}: new passwords");
                    });
                }

            case "trust-list" when command.Length == 1:
                {
                    if (services.GetRequiredService<ITrustListApproval>().GetPending() is not { } pending)
                    {
                        await output.WriteLineAsync("No downloaded trust list waits for the approval.".AsMemory(), cancellationToken);
                        return 0;
                    }

                    await output.WriteLineAsync($"A trust list downloaded {pending.ObtainedAt:u} waits for the approval: it brings {pending.Authorities.Count} CA certificates nobody trusted before.".AsMemory(), cancellationToken);
                    foreach (var authority in pending.Authorities)
                    {
                        await output.WriteLineAsync($"  {authority.Subject}\n    issued by {authority.Issuer}\n    valid {authority.NotBefore:u} – {authority.NotAfter:u}\n    SHA-256 {authority.Fingerprint}".AsMemory(), cancellationToken);
                    }

                    await output.WriteLineAsync($"Compare the fingerprints with the ones the Central Certification Authority publishes, then run: trust-list approve {pending.Tag}".AsMemory(), cancellationToken);
                    return 0;
                }

            case "trust-list" when command.Length == 3 && string.Equals(command[1], "approve", StringComparison.OrdinalIgnoreCase):
                {
                    if (await services.GetRequiredService<ITrustListApproval>().ApproveAsync(command[2], cancellationToken) is not { } approved)
                    {
                        await error.WriteLineAsync($"No downloaded trust list with the tag {command[2]} waits for the approval (run trust-list to see the one that does).".AsMemory(), cancellationToken);
                        return 1;
                    }

                    await output.WriteLineAsync($"The trust list {approved.Tag} is current: its {approved.Authorities.Count} new CA certificates are trusted. Restart the running servers of the cabinet (or wait for their next refresh of the list).".AsMemory(), cancellationToken);
                    return 0;
                }

            case "audit-archive" when command.Length == 2:
                {
                    await using var archive = await services.GetRequiredService<AuditTrailArchive>().OpenAsync(command[1], cancellationToken);
                    if (archive is null)
                    {
                        await error.WriteLineAsync($"No archive {command[1]} in {services.GetRequiredService<AuditTrailArchive>().Folder}.".AsMemory(), cancellationToken);
                        return 1;
                    }

                    using var reader = new StreamReader(archive);
                    while (await reader.ReadLineAsync(cancellationToken) is { } line)
                    {
                        await output.WriteLineAsync(line.AsMemory(), cancellationToken);
                    }

                    return 0;
                }

            default:
                await error.WriteLineAsync("Usage: migrate | backup CODE|--all | restore CODE FOLDER | rotate-passwords CODE|--all | trust-list [approve TAG] | audit-archive FILE".AsMemory(), cancellationToken);
                return 2;
        }
    }

    /// <summary>
    /// Does the work for each organization, going on after a failure (one organization's database that is down does not
    /// stop the backups of the others) and reporting every failure.
    /// </summary>
    /// <param name="organizations">The organizations.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="work">The work.</param>
    /// <returns>The exit code: 0 when every organization succeeded, else 1.</returns>
    private static async Task<int> RunForEachAsync(List<Organization> organizations, TextWriter error, Func<Organization, Task> work)
    {
        var failed = 0;
        foreach (var organization in organizations)
        {
            try
            {
                await work(organization);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed++;
                await error.WriteLineAsync($"{organization.Code}: FAILED: {exception.Message}");
            }
        }

        if (failed > 0)
        {
            await error.WriteLineAsync($"{failed} of {organizations.Count} organizations failed.");
        }

        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// The organizations a command works on (every one that is not being created or deleted, or the one of the code).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="choice">A code or <c>--all</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations (null: no organization has the code).</returns>
    private static async Task<List<Organization>?> ChooseOrganizationsAsync(IServiceProvider services, string choice, CancellationToken cancellationToken)
    {
        var registry = services.GetRequiredService<OrganizationRegistry>();
        var all = (await registry.GetAllAsync(cancellationToken)).Where(static o => o.State is OrganizationState.Active or OrganizationState.Suspended).ToList();
        if (choice == "--all")
        {
            return all;
        }

        return all.FirstOrDefault(o => string.Equals(o.Code, choice, StringComparison.OrdinalIgnoreCase)) is { } chosen ? [chosen] : null;
    }

    /// <summary>
    /// Reports a code no organization has.
    /// </summary>
    /// <param name="error">Where the failures go.</param>
    /// <param name="code">The code.</param>
    /// <returns>The exit code 1.</returns>
    private static async Task<int> ReportUnknownAsync(TextWriter error, string code)
    {
        await error.WriteLineAsync($"No organization with the code {code} (one that is active or suspended).");
        return 1;
    }
}
