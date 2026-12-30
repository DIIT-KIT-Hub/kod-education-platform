using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Web.Hosting;

/// <summary>
/// The operator's commands: the application started with a command does that work with its usual settings and stops,
/// without serving requests.
/// <list type="bullet">
/// <item><c>migrate</c>: migrates the master and every organization's database and seeds (what every start does).</item>
/// <item><c>backup CODE|--all</c>: an encrypted backup of an organization (its database and files) into
/// <c>Organizations:BackupRoot</c>; <c>backup platform</c> of the master database and the platform's files, encrypted for
/// the certificate of Data Protection (audit finding DB-06, <see cref="PlatformBackups"/>).</item>
/// <item><c>restore CODE FOLDER [--without-trail] [--take-storage]</c>: replaces an organization's database and files with its backup; the
/// audit trail that goes is kept in an archive first, and only <c>--without-trail</c> lets the restore go on when it cannot
/// be (audit finding DB-04). <c>restore platform FOLDER [--take-storage]</c> restores the master on a server that lost
/// it. Neither touches an object storage a cabinet at work holds, unless <c>--take-storage</c> says that nobody uses it (review
/// R5-E01, <see cref="StorageClaim"/>).</item>
/// <item><c>rotate-passwords CODE|--all</c>: new random passwords of an organization's database roles.</item>
/// <item><c>rotate-file-key CODE|platform|--all</c>: a new key of the files of an organization or of the platform; every
/// file and audit archive is encrypted again while the cabinet works, and the previous key is removed once all of them read
/// with the new one (audit finding DB-12, <see cref="FileKeyRotation"/>). Run again, it goes on with a change cut off.</item>
/// <item><c>trust-list</c>: the downloaded trust list held for the operator's approval, with the new CA certificates and
/// servers of providers it brings; <c>trust-list approve TAG</c> records the approval in the master database for every
/// server and makes it current here (reviews R3-N01, R3-T06).</item>
/// <item><c>audit-archive CODE|platform|--all YYYY-MM-DD</c>: archives the audit entries of a trail older than the day
/// (UTC) into an encrypted file and removes them, recording the archiving in the trail (<see cref="AuditArchives"/>);
/// <c>audit-archive show CODE|platform FILE</c> prints the entries of an archive (a path, or a name in its folder; the
/// trail a deleted organization left and its earlier archives are the platform's, read with the platform's key also
/// under its former code: reviews I8.4 and R5-Q01).</item>
/// <item><c>audit-verify CODE|platform|--all</c>: verifies the chain of a trail whole (<see cref="AuditTrails"/>: every
/// entry against its link, the checkpoints against their copies outside the database) and prints what it found; a break
/// is audited and logged as critical, exit 1. <c>audit-verify accept CODE|platform --yes</c> accepts a trail as it is
/// after a break: the entries outside the chain are taken in and the verification starts at a new checkpoint (audited).</item>
/// <item><c>outbox dead CODE|platform|--all</c>: the dead outbox messages of a database (event, moments, attempts, last
/// error; never the payload); <c>outbox retry CODE|platform ID|--all</c> brings one or every dead message back (no attempt
/// counted, due at once: a running dispatcher delivers it at its next sweep); <c>outbox discard CODE|platform ID --yes</c>
/// removes one for good. Both changes are audited in the trail of that database (review R4-Q06,
/// <see cref="OutboxAdministration"/>), a discarded one's whole error only in the log and the platform's trail (review
/// R4-W05).</item>
/// <item><c>email dead</c>: the dead e-mails of the queue (moments, attempts, last error, the recipient's domain; never
/// the address or the content) and how many only wait for a later attempt; <c>email retry ID|--all</c> brings one or
/// every dead e-mail back (no attempt counted, due at once: a running server tries it at its next round, also while it
/// pauses after a failure of the mail server); <c>email resume</c> makes every waiting e-mail due again once the mail
/// server or its settings are repaired and ends the pause of every running server (reviews R4-X05, R4-A01); <c>email discard ID --yes</c> removes a dead one for good. The
/// changes are audited in the platform's trail (review R4-W02, <see cref="EmailAdministration"/>).</item>
/// <item><c>email domain</c>: checks the records that protect the sender's domain from forged letters (SPF, DMARC, the DKIM
/// key of <c>Email:DkimSelector</c>); exit 1 when one is missing (<see cref="SenderDomain"/>).</item>
/// <item><c>platform-key lost [--yes]</c>: when the key of the platform's files is lost for good and the start stops with
/// <c>PlatformKeyMissingException</c>, lists what it encrypted; with <c>--yes</c> moves those files and archives aside,
/// forgets the rows that name them, audits it and creates a new key (review R5-Y01, <see cref="PlatformKeyLoss"/>).</item>
/// <item><c>grant-administrator EMAIL [--yes]</c>: when nobody can administer the platform any more, says what would make
/// an existing account its administrator; with <c>--yes</c> gives it the administrator's role in an active organization and
/// unblocks it, audited (audit findings TEN-03, TEN-04; <see cref="AdministratorGrants"/>).</item>
/// <item><c>anonymize-account EMAIL [--yes]</c>: says what the erasure of a blocked account's personal data changes and
/// what stays; with <c>--yes</c> does it, audited (audit finding DB-13; <see cref="AccountAnonymization"/>).</item>
/// <item><c>storage copy --to s3|folder [--verify]</c>: copies every stored file to the other store (<see cref="StorageCopy"/>).</item>
/// <item><c>maintenance status | on read-only|full […] | until "YYYY-MM-DD HH:mm" | off</c>: shows, begins or plans, prolongs
/// and ends the maintenance of the cabinet (ADR 0011, <see cref="MaintenanceOrder"/>), audited; the running processes find
/// the change in the database within <c>Maintenance:RefreshSeconds</c>.</item>
/// </list>
/// </summary>
internal static partial class OperatorCommands
{
    /// <summary>
    /// What a cancelled command says (review R5-W03): nothing pretends the whole command was undone.
    /// </summary>
    internal const string CancelledMessage = "Stopped. What was finished before stays; the step under way was rolled back where it could be (the log names the steps; a restore cut off during its replacement is finished by the next start, backup, restore or resumption).";

    /// <summary>
    /// Lets a restore go on when the audit trail it replaces cannot be kept (audit finding DB-04).
    /// </summary>
    private const string WithoutTrail = "--without-trail";

    /// <summary>
    /// Lets a restore go on although a cabinet said a moment ago that it works with the object storage (review R5-E01).
    /// </summary>
    private const string TakeStorage = "--take-storage";

    /// <summary>
    /// The usage of the commands.
    /// </summary>
    private const string Usage = "Usage: migrate | backup CODE|platform|--all | restore CODE FOLDER [--without-trail] [--take-storage] | restore platform FOLDER [--take-storage] | rotate-passwords CODE|--all | rotate-file-key CODE|platform|--all | trust-list [approve TAG] | audit-archive CODE|platform|--all YYYY-MM-DD | audit-archive show CODE|platform FILE | audit-verify CODE|platform|--all | audit-verify accept CODE|platform --yes | outbox dead CODE|platform|--all | outbox retry CODE|platform ID|--all | outbox discard CODE|platform ID --yes | email dead | email retry ID|--all | email resume | email discard ID --yes | email domain | platform-key lost [--yes] | grant-administrator EMAIL [--yes] | anonymize-account EMAIL [--yes] | storage copy --to s3|folder [--verify] | maintenance status | maintenance on read-only|full [--from \"YYYY-MM-DD HH:mm\"] [--until \"YYYY-MM-DD HH:mm\" | --for MINUTES] [--announce-from \"YYYY-MM-DD HH:mm\"] [--auto-end] [--message-uk \"…\"] [--message-en \"…\"] | maintenance until \"YYYY-MM-DD HH:mm\" | maintenance off (Kyiv time)";

    /// <summary>
    /// The commands.
    /// </summary>
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase) { "migrate", "backup", "restore", "rotate-passwords", "rotate-file-key", "trust-list", "audit-archive", "audit-verify", "outbox", "email", "platform-key", "grant-administrator", "anonymize-account", "storage", MaintenanceOrder.Name };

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

        if (string.Equals(args[0], MaintenanceOrder.Name, StringComparison.OrdinalIgnoreCase))
        {
            var own = MaintenanceOrder.CountArguments(args);
            return (args[..own], args[own..]);
        }

        var command = args.TakeWhile(static a => !a.StartsWith("--", StringComparison.Ordinal) || a is "--all" or "--yes" or "--to" or "--verify" or WithoutTrail or TakeStorage).ToArray();
        return (command, args[command.Length..]);
    }

    /// <summary>
    /// Why a command must not run under this account: a command run as root (<c>sudo … restore</c>) writes backups, files
    /// and folders the service's own account cannot read afterwards (review R5-T04). The service's account runs the
    /// commands; a container that runs everything as root says so with <c>ODC_ALLOW_ROOT=true</c>.
    /// </summary>
    /// <param name="privileged">Whether the process runs as root (the superuser of a Unix system).</param>
    /// <param name="allowRoot">The value of <c>ODC_ALLOW_ROOT</c>.</param>
    /// <returns>The reason to refuse, or null when the command may run.</returns>
    public static string? RefuseAccount(bool privileged, string? allowRoot)
        => privileged && !string.Equals(allowRoot, "true", StringComparison.OrdinalIgnoreCase)
            ? "Run the command as the account of the service (for example sudo -u odc dotnet ODC.Web.dll …), not as root: the files it writes would stay unreadable for the service. A container that runs the service as root may set ODC_ALLOW_ROOT=true."
            : null;

    /// <summary>
    /// Checks the settings before a command (review R4-W05): wrong ones are named on the error stream and the command
    /// exits 2 like for wrong arguments, instead of an unhandled exception with its stack trace. The start exits 2 for them
    /// too (<c>Program</c>), so its service manager does not repeat it.
    /// </summary>
    /// <param name="services">The services of the application.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the command may run.</returns>
    public static async Task<bool> CheckSettingsAsync(IServiceProvider services, TextWriter error, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            await services.ValidateSettingsAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await TryWriteAsync(error, DescribeRefusal(exception));
            return false;
        }
    }

    /// <summary>
    /// What a command or a start that could not run says of its settings: every failure of the checks on a line of its own.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <param name="start">Whether the server was starting, not a command.</param>
    /// <returns>The text.</returns>
    public static string DescribeRefusal(Exception exception, bool start = false)
    {
        ArgumentNullException.ThrowIfNull(exception);
        IEnumerable<Exception> failures = exception is AggregateException several ? several.Flatten().InnerExceptions : [exception];
        var lines = failures.SelectMany(static failure => failure is OptionsValidationException wrong ? wrong.Failures : [failure.Message]).Distinct();
        return $"The settings do not allow the {(start ? "server to start" : "command to run")}:\n  {string.Join("\n  ", lines)}";
    }

    /// <summary>
    /// Cancels a command on the first Ctrl+C; a second one is left to the system (the process ends at once).
    /// </summary>
    /// <param name="stop">The command's cancellation.</param>
    /// <param name="press">The key press.</param>
    /// <param name="error">Where the notice goes.</param>
    public static void Stop(CancellationTokenSource stop, ConsoleCancelEventArgs press, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(stop);
        ArgumentNullException.ThrowIfNull(press);
        ArgumentNullException.ThrowIfNull(error);
        if (stop.IsCancellationRequested)
        {
            return;
        }

        press.Cancel = true;
        stop.Cancel();
        TryWrite(error, "Stopping… (press Ctrl+C again to end at once)");
    }

    /// <summary>
    /// Cancels a command on the first <c>SIGTERM</c>, <c>SIGHUP</c> or <c>SIGQUIT</c> as the first Ctrl+C does (review
    /// R5-N08): <c>systemctl stop</c>, a closed terminal or an SSH session that ends would otherwise end the process at
    /// once, between two steps of a restore.
    /// </summary>
    /// <param name="stop">The command's cancellation.</param>
    /// <param name="error">Where the notice goes.</param>
    /// <returns>The registrations; disposing them gives the signals back.</returns>
    public static IDisposable CancelOnSignals(CancellationTokenSource stop, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(stop);
        ArgumentNullException.ThrowIfNull(error);
        var registrations = new List<PosixSignalRegistration>();
        foreach (var signal in (PosixSignal[])[PosixSignal.SIGTERM, PosixSignal.SIGHUP, PosixSignal.SIGQUIT])
        {
            try
            {
                registrations.Add(PosixSignalRegistration.Create(signal, context => Stop(stop, context, error)));
            }
            catch (PlatformNotSupportedException)
            {
                // A system without that signal (Windows has no SIGQUIT of its own console): Ctrl+C still cancels.
            }
        }

        return new Registrations(registrations);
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
    /// of them, a command that failed or was cancelled), 2 wrong arguments (or settings:
    /// <see cref="CheckSettingsAsync"/>).</returns>
    public static async Task<int> RunAsync(IServiceProvider root, string[] command, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        // A command that fails (a restore whose backup is damaged, a migration a database refuses, an approval the master
        // database refuses) or is cancelled with Ctrl+C ends with exit code 1 and one line on the error stream, as the
        // commands that report a failure themselves do: an unhandled exception would end the process with a code of the
        // runtime's and a stack trace (the log keeps the exception).
        try
        {
            return await RunCommandAsync(root, command, output, error, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Truthful (review R5-W03): the steps a command finished stay (a backup of another organization, a migrated
            // database), and only the step under way was rolled back where it could be.
            await TryWriteAsync(error, CancelledMessage);
            return 1;
        }
        catch (Exception exception)
        {
            LogCommandFailed(root.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(OperatorCommands)), exception, command[0]);
            await TryWriteAsync(error, $"FAILED: {exception.Message} (the log has the details)");
            return 1;
        }
    }

    /// <summary>
    /// What a stopping signal does to a command (review R5-N08): the first cancels the command and keeps the process
    /// running so the step under way rolls back; a later one is left to the system (the process ends at once). The
    /// cancellation comes before the notice (review R4-Z05): <c>SIGHUP</c> says that the terminal is gone, so the write may
    /// fail, and a failure in a signal's handler ends the process.
    /// </summary>
    /// <param name="stop">The command's cancellation.</param>
    /// <param name="context">The signal.</param>
    /// <param name="error">Where the notice goes.</param>
    internal static void Stop(CancellationTokenSource stop, PosixSignalContext context, TextWriter error)
    {
        if (stop.IsCancellationRequested)
        {
            return;
        }

        context.Cancel = true;
        stop.Cancel();
        TryWrite(error, $"Stopping on {context.Signal}… (a second signal ends the process at once)");
    }

    /// <summary>
    /// Writes a line to a stream that may be closed already (a terminal that went away: <c>EIO</c>).
    /// </summary>
    /// <param name="target">The stream.</param>
    /// <param name="line">The line.</param>
    private static void TryWrite(TextWriter target, string line)
    {
        try
        {
            target.WriteLine(line);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or UnauthorizedAccessException)
        {
            // Nobody reads it: the log has what matters.
        }
    }

    /// <summary>
    /// Writes a command's last line to a stream that may be closed already: the exit code stands either way.
    /// </summary>
    /// <param name="target">The stream.</param>
    /// <param name="line">The line.</param>
    /// <returns>A task.</returns>
    private static async Task TryWriteAsync(TextWriter target, string line)
    {
        try
        {
            await target.WriteLineAsync(line.AsMemory(), CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or UnauthorizedAccessException)
        {
            // As above.
        }
    }

    /// <summary>
    /// Reads the arguments of a restore.
    /// </summary>
    /// <param name="command">The command and its arguments.</param>
    /// <returns>The folder and the flags, or <see langword="null"/> when they are wrong.</returns>
    private static RestoreOrder? ReadRestore(string[] command)
    {
        string[] flags = command.Length > 3 ? command[3..] : [];
        if (command.Length < 3
            || command[1].StartsWith("--", StringComparison.Ordinal)
            || command[2].StartsWith("--", StringComparison.Ordinal)
            || flags.Distinct(StringComparer.Ordinal).Count() != flags.Length
            || !flags.All(static f => f is WithoutTrail or TakeStorage))
        {
            return null;
        }

        return new RestoreOrder(command[2], flags.Contains(WithoutTrail, StringComparer.Ordinal), flags.Contains(TakeStorage, StringComparer.Ordinal));
    }

    /// <summary>
    /// Runs a command; its failures are exceptions <see cref="RunAsync"/> turns into the exit code.
    /// </summary>
    /// <param name="root">The services of the application (built, not started).</param>
    /// <param name="command">The command and its arguments.</param>
    /// <param name="output">Where the results go (the console).</param>
    /// <param name="error">Where the failures go (the console's error stream).</param>
    /// <param name="cancellationToken">The cancellation token (the application stopping).</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> RunCommandAsync(IServiceProvider root, string[] command, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var name = command.Length > 0 ? command[0].ToLowerInvariant() : string.Empty;

        // A command runs without the start: the master's application role, its password (derived from the owner's, which
        // may have been rotated since the last start) and its privileges are repaired first, so the command connects
        // (review R5-Q05) — under the start's lock, so a server starting meanwhile never changes the same role at the same
        // moment (review R4-X03). "migrate" runs the start's steps, which do it after the master's migration, and
        // "restore platform" does it once there is a master.
        var platform = command.Length > 1 && string.Equals(command[1], AuditArchives.PlatformTrail, StringComparison.OrdinalIgnoreCase);
        if (name is not ("migrate" or "") && !(name == "restore" && platform) && services.GetService<DatabaseInitializer>() is { } initializer)
        {
            // A master a cut-off restore left holds the copy's sign-ins and decisions still (review R5-C06).
            if (await services.GetRequiredService<PlatformRestoreCompletion>().IsPendingAsync(cancellationToken))
            {
                await error.WriteLineAsync("A restore of the platform is not finished: run it again with the same folder (restore platform FOLDER); migrate and a start of the cabinet finish it too once its dump went in, and say so when it did not. Nothing was done.".AsMemory(), cancellationToken);
                return 1;
            }

            await initializer.RepairMasterRoleAsync(cancellationToken);
        }

        switch (name)
        {
            case "migrate" when command.Length == 1:
                {
                    var start = services.GetRequiredService<DatabaseInitializer>();
                    await start.InitializeAsync(cancellationToken);

                    // A restore of the platform that was cut off is finished by these steps: the operator sees what it
                    // cancelled and erased here, as the restore itself would have shown it (review R5-D07).
                    if (start.FinishedRestore is { } finished)
                    {
                        await output.WriteLineAsync("A restore of the platform that was cut off was finished:".AsMemory(), cancellationToken);
                        await ReportPlatformRestoreAsync(finished, services.GetRequiredService<ErasureLedger>().File, output, error, cancellationToken);
                        await output.WriteLineAsync("Check the platform's trail (audit-verify platform) and restore every organization whose database is gone (restore CODE FOLDER --without-trail) before the servers start.".AsMemory(), cancellationToken);
                    }

                    // Databases older than the record of the erased accounts (a physical restore of the cluster to an
                    // earlier moment) hold the data of people erased since: said here too, not in the log alone (review
                    // R5-D02). It fails nothing: the databases are migrated, and the operator decides what follows.
                    if (start.ReturnedErasures.Count > 0)
                    {
                        await error.WriteLineAsync($"The master database holds the data of {start.ReturnedErasures.Count} account(s) that {services.GetRequiredService<ErasureLedger>().File} names as erased: the databases are older than that record, so whatever was erased, deleted or cancelled since is not in them.".AsMemory(), cancellationToken);
                        foreach (var account in start.ReturnedErasures)
                        {
                            await error.WriteLineAsync($"  {account}".AsMemory(), cancellationToken);
                        }

                        await error.WriteLineAsync("Before people work in the cabinet: erase these accounts again (anonymize-account EMAIL --yes, each blocked and without a position first) and check every organization whose deletion was decided or cancelled since (docs/INCIDENT-RESPONSE.md).".AsMemory(), cancellationToken);
                    }

                    // An organization whose lifecycle lock another operation held past Organizations:StartLockWaitSeconds
                    // was left out (review R4-Y04): it is named, and the command fails, so the operator runs it again.
                    var deferred = services.GetRequiredService<OrganizationSchema>().GetDeferredOrganizations();
                    if (deferred.Count > 0)
                    {
                        var codes = (await services.GetRequiredService<OrganizationRegistry>().GetAllAsync(cancellationToken))
                            .Where(o => deferred.Contains(o.Id))
                            .Select(static o => o.Code);
                        await error.WriteLineAsync($"Not migrated: {string.Join(", ", codes)} — another operation (a backup, a restore, a deletion) held the organization past Organizations:StartLockWaitSeconds. Run migrate again once it has finished.".AsMemory(), cancellationToken);
                        return 1;
                    }

                    await output.WriteLineAsync("The databases are up to date.".AsMemory(), cancellationToken);
                    return 0;
                }

            case "storage" when command is [_, "copy", "--to", "s3" or "folder"] or [_, "copy", "--to", "s3" or "folder", "--verify"]:
                return await RunStorageCopyAsync(services, command[3] == "s3", command.Length == 5, output, error, cancellationToken);

            case "platform-key" when command is [_, "lost"] or [_, "lost", "--yes"]:
                return await RunPlatformKeyLostAsync(services, command.Length == 3, output, error, cancellationToken);

            case "grant-administrator" when command is [_, not ("--yes" or "--all")] or [_, not ("--yes" or "--all"), "--yes"]:
                return await RunGrantAdministratorAsync(services, command[1], command.Length == 3, output, error, cancellationToken);

            case "anonymize-account" when command is [_, not ("--yes" or "--all")] or [_, not ("--yes" or "--all"), "--yes"]:
                return await RunAnonymizeAccountAsync(services, command[1], command.Length == 3, output, error, cancellationToken);

            case "backup" when command.Length == 2 && platform:
                {
                    var written = await services.GetRequiredService<BackupRunner>().RunAsync(BackupTarget.Platform, BackupTrigger.Operator, cancellationToken);
                    await output.WriteLineAsync($"platform: {written.Folder} (it opens with the certificate of DataProtection:CertificatePath: keep that certificate and its password apart from the backups)".AsMemory(), cancellationToken);
                    foreach (var unreadable in written.UnreadableFiles)
                    {
                        await error.WriteLineAsync($"platform: the file does not read with the keys in the backup: {unreadable}. It is in the backup as it is.".AsMemory(), cancellationToken);
                    }

                    if (written.UnreadableFiles.Count > 0)
                    {
                        await error.WriteLineAsync("The backup is kept, but the files above would not read after a restore: bring them back from an earlier backup or move them away, then make a new backup.".AsMemory(), cancellationToken);
                        return 1;
                    }

                    return 0;
                }

            case "backup" when command.Length == 2:
                {
                    if (await ChooseOrganizationsAsync(services, command[1], cancellationToken) is not { } organizations)
                    {
                        return await ReportUnknownAsync(error, command[1]);
                    }

                    // Under the organization's lifecycle lock (review R5-08): a rotation, a restore, a suspension or a
                    // deletion under way finishes first, and the organization is read again.
                    return await RunForEachAsync(organizations, error, async organization =>
                    {
                        var made = await services.GetRequiredService<BackupRunner>().RunAsync(new BackupTarget(organization.Id, organization.Code), BackupTrigger.Operator, cancellationToken);
                        await output.WriteLineAsync($"{organization.Code}: {made.Folder}".AsMemory(), cancellationToken);
                    });
                }

            case "restore" when platform && ReadRestore(command) is { WithoutTrail: false } order:
                {
                    // Before anything else: an empty master here says nothing of whose files the bucket holds.
                    await services.GetRequiredService<StorageClaim>().EnsureFreeAsync(ownIsAllowed: false, order.TakeStorage, cancellationToken);
                    var restored = await services.GetRequiredService<PlatformBackups>().RestoreAsync(order.Folder, cancellationToken);
                    await ReportPlatformRestoreAsync(restored, services.GetRequiredService<ErasureLedger>().File, output, error, cancellationToken);

                    // The copies of the checkpoints outside the database may know a longer trail than the backup's: the
                    // operator sees it now, and accepts it as explained by this restore.
                    if (await ReportChainAsync(AuditArchives.PlatformTrail, null, services.GetRequiredService<AuditTrails>(), accept: false, output, error, cancellationToken) != 0)
                    {
                        await error.WriteLineAsync("The platform's trail lost the entries written since the backup. Compare the breaks above with its date, then run: audit-verify accept platform --yes".AsMemory(), cancellationToken);
                    }

                    await output.WriteLineAsync("Now restore every organization whose database is gone: restore CODE FOLDER --without-trail; then start the servers.".AsMemory(), cancellationToken);
                    return 0;
                }

            case "restore" when !platform && ReadRestore(command) is { } order:
                {
                    if (await ChooseOrganizationsAsync(services, command[1], cancellationToken) is not [var organization])
                    {
                        return await ReportUnknownAsync(error, command[1]);
                    }

                    // With --without-trail an active one whose database is gone may be restored too (a lost server):
                    // OrganizationBackups decides it under the lock.
                    if (organization.State != OrganizationState.Suspended && !order.WithoutTrail)
                    {
                        await error.WriteLineAsync($"{organization.Code}: suspend the organization first (Administration → Organizations); a backup is restored only into a suspended one, or with --without-trail into one whose database is gone.".AsMemory(), cancellationToken);
                        return 1;
                    }

                    await services.GetRequiredService<StorageClaim>().EnsureFreeAsync(ownIsAllowed: true, order.TakeStorage, cancellationToken);

                    // Under the organization's lifecycle lock (review R5-08), where the state is checked again: a
                    // resumption or a deletion that began meanwhile is never raced.
                    var outcome = await services.GetRequiredService<OrganizationProvisioning>().RestoreAsync(organization.Id, order.Folder, order.WithoutTrail, cancellationToken);
                    var next = organization.State == OrganizationState.Suspended ? "Resume the organization in the administration; other servers of the cabinet must restart (they keep the old database's type identifiers)." : "Start (or restart) the servers of the cabinet.";
                    await output.WriteLineAsync($"{organization.Code}: restored the backup of {outcome.Backup.CreatedAt:u} (an older one was migrated to the current schema). {next}".AsMemory(), cancellationToken);
                    await ReportRestoreAsync(organization.Code, outcome, output, error, cancellationToken);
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

                        // The command waits for another operation on the organization (a backup) as long as it takes.
                        var rotated = await own.ServiceProvider.GetRequiredService<OrganizationProvisioning>().RotatePasswordsAsync(organization.Id, Timeout.InfiniteTimeSpan, cancellationToken);
                        if (!rotated.IsSuccess)
                        {
                            throw new InvalidOperationException(rotated.Error.Message);
                        }

                        await output.WriteLineAsync($"{organization.Code}: new passwords".AsMemory(), cancellationToken);
                    });
                }

            case "rotate-file-key" when command.Length == 2:
                return await RunRotateFileKeyAsync(services, command[1], output, error, cancellationToken);

            case "trust-list" when command.Length == 1:
                {
                    if (await services.GetRequiredService<ITrustListApproval>().GetPendingAsync(cancellationToken) is not { } pending)
                    {
                        await output.WriteLineAsync("No downloaded trust list waits for the approval.".AsMemory(), cancellationToken);
                        return 0;
                    }

                    await output.WriteLineAsync($"A trust list downloaded {pending.ObtainedAt:u} waits for the approval: it brings {pending.Authorities.Count} CA certificates and {pending.Servers.Count} servers of providers nobody trusted before.".AsMemory(), cancellationToken);
                    foreach (var authority in pending.Authorities)
                    {
                        await output.WriteLineAsync($"  {authority.Subject}\n    issued by {authority.Issuer}\n    valid {authority.NotBefore:u} – {authority.NotAfter:u}\n    SHA-256 {authority.Fingerprint}".AsMemory(), cancellationToken);
                    }

                    foreach (var server in pending.Servers)
                    {
                        await output.WriteLineAsync($"  server {server}".AsMemory(), cancellationToken);
                    }

                    await output.WriteLineAsync($"Compare the fingerprints and servers with the ones the Central Certification Authority and the providers publish, then run: trust-list approve {pending.Tag}".AsMemory(), cancellationToken);
                    return 0;
                }

            case "trust-list" when command.Length == 3 && string.Equals(command[1], "approve", StringComparison.OrdinalIgnoreCase):
                {
                    if (await services.GetRequiredService<ITrustListApproval>().ApproveAsync(command[2], cancellationToken) is not { } approved)
                    {
                        await error.WriteLineAsync($"No downloaded trust list with the tag {command[2]} waits for the approval (run trust-list to see the one that does).".AsMemory(), cancellationToken);
                        return 1;
                    }

                    await output.WriteLineAsync($"The trust list {approved.Tag} is current: its {approved.Authorities.Count} new CA certificates and {approved.Servers.Count} new servers are trusted on every server of the cabinet, which takes it at its next readiness check or refresh of the list (or a restart).".AsMemory(), cancellationToken);
                    return 0;
                }

            case "audit-archive" when command.Length == 3 && !string.Equals(command[1], "show", StringComparison.OrdinalIgnoreCase):
                {
                    if (!DateOnly.TryParseExact(command[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                    {
                        break;
                    }

                    var before = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                    var archives = services.GetRequiredService<AuditArchives>();
                    List<Organization> organizations = [];
                    if (!platform)
                    {
                        if (await ChooseOrganizationsAsync(services, command[1], cancellationToken) is not { } chosen)
                        {
                            return await ReportUnknownAsync(error, command[1]);
                        }

                        organizations = chosen;
                    }

                    var failed = 0;
                    if (platform || command[1] == "--all")
                    {
                        failed = await ReportArchiveAsync(AuditArchives.PlatformTrail, () => archives.ArchiveAsync(null, before, cancellationToken), output, error);
                    }

                    var organizationsFailed = await RunForEachAsync(organizations, error, async organization =>
                    {
                        if (await ReportArchiveAsync(organization.Code, () => archives.ArchiveAsync(organization, before, cancellationToken), output, error) != 0)
                        {
                            throw new InvalidOperationException("The trail was not archived.");
                        }
                    });
                    return failed == 0 && organizationsFailed == 0 ? 0 : 1;
                }

            case "audit-archive" when command.Length == 4 && string.Equals(command[1], "show", StringComparison.OrdinalIgnoreCase):
                {
                    var organization = await ChooseArchiveOwnerAsync(services, command[2], command[3], error, cancellationToken);
                    try
                    {
                        await foreach (var entry in services.GetRequiredService<AuditArchives>().ReadAsync(organization, command[3], cancellationToken))
                        {
                            await output.WriteLineAsync(entry.AsMemory(), cancellationToken);
                        }
                    }
                    catch (FileNotFoundException)
                    {
                        await error.WriteLineAsync($"No archive {command[3]} (nor in {services.GetRequiredService<AuditArchives>().Folder}).".AsMemory(), cancellationToken);
                        return 1;
                    }
                    catch (Exception exception) when (exception is System.Security.Cryptography.CryptographicException or EndOfStreamException or InvalidDataException)
                    {
                        // Review R5-W03: an archive neither key reads whole is said to be so, not a stack trace.
                        var which = organization is null ? "The platform's key does not read" : $"Neither the key of the organization {organization.Code} nor the platform's reads";
                        await error.WriteLineAsync($"{which} the archive {command[3]} whole: it belongs to another organization or to a deleted one whose key is gone, or it is damaged or cut off.".AsMemory(), cancellationToken);
                        return 1;
                    }

                    return 0;
                }

            case "audit-verify" when command.Length == 2 && !string.Equals(command[1], "accept", StringComparison.OrdinalIgnoreCase):
            case "audit-verify" when command.Length == 4 && string.Equals(command[1], "accept", StringComparison.OrdinalIgnoreCase) && command[3] == "--yes" && command[2] != "--all":
                return await RunAuditVerifyAsync(services, command, output, error, cancellationToken);

            case "outbox" when command.Length == 3 && string.Equals(command[1], "dead", StringComparison.OrdinalIgnoreCase):
            case "outbox" when command.Length == 4 && string.Equals(command[1], "retry", StringComparison.OrdinalIgnoreCase) && (command[3] == "--all" || Guid.TryParse(command[3], out _)):
            case "outbox" when command.Length is 4 or 5 && string.Equals(command[1], "discard", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(command[3], out _) && (command.Length == 4 || command[4] == "--yes"):
                return await RunOutboxAsync(services, command, output, error, cancellationToken);

            case "email" when command.Length == 2 && string.Equals(command[1], "domain", StringComparison.OrdinalIgnoreCase):
                return await RunEmailDomainAsync(services.GetRequiredService<SenderDomain>(), output, error, cancellationToken);

            case "email" when command.Length == 2 && (string.Equals(command[1], "dead", StringComparison.OrdinalIgnoreCase) || string.Equals(command[1], "resume", StringComparison.OrdinalIgnoreCase)):
            case "email" when command.Length == 3 && string.Equals(command[1], "retry", StringComparison.OrdinalIgnoreCase) && (command[2] == "--all" || Guid.TryParse(command[2], out _)):
            case "email" when command.Length is 3 or 4 && string.Equals(command[1], "discard", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(command[2], out _) && (command.Length == 3 || command[3] == "--yes"):
                return await RunEmailAsync(services.GetRequiredService<EmailAdministration>(), command, output, error, cancellationToken);

            case MaintenanceOrder.Name when MaintenanceOrder.Read(command, (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow()) is { } order:
                return await RunMaintenanceAsync(services, order, output, error, cancellationToken);
        }

        await error.WriteLineAsync(Usage.AsMemory(), cancellationToken);
        return 2;
    }

    /// <summary>
    /// Says what a restore left for the operator: where the replaced audit trail is, whether its chain goes on, files no key
    /// opens and a backup made with an earlier key.
    /// </summary>
    /// <param name="code">The organization's code.</param>
    /// <param name="outcome">What the restore did.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the warnings go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task ReportRestoreAsync(string code, RestoreOutcome outcome, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (outcome.Replaced.Archive is { File: { } file } archive)
        {
            await output.WriteLineAsync($"{code}: the audit trail it replaced is kept in {file} (SHA-256 {archive.Sha256}); read it with: audit-archive show platform {Path.GetFileName(file)}".AsMemory(), cancellationToken);
        }
        else
        {
            await error.WriteLineAsync($"{code}: the audit trail before the restore was NOT kept ({outcome.Replaced.Lost ?? "it was empty"}).".AsMemory(), cancellationToken);
        }

        if (outcome.TrailProblems is { } problems)
        {
            await error.WriteLineAsync($"{code}: the chain of its audit trail was not accepted: {problems}. Once it is explained and the organization works again, run: audit-verify accept {code} --yes".AsMemory(), cancellationToken);
        }

        if (outcome.EarlierKey)
        {
            await output.WriteLineAsync($"{code}: the backup was made with an earlier key of the files; its files have the current one now. If that key was changed because somebody else had it, make sure of where this backup comes from.".AsMemory(), cancellationToken);
        }

        if (outcome.ErasedAgain > 0)
        {
            await output.WriteLineAsync($"{code}: {outcome.ErasedAgain} accounts erased since the backup held their data again; they were erased again. The backup folder itself still holds it: delete the folder when its retention ends.".AsMemory(), cancellationToken);
        }

        foreach (var unreadable in outcome.UnreadableFiles)
        {
            await error.WriteLineAsync($"{code}: no key of the organization opens the file {unreadable} of the backup; it was restored as it was.".AsMemory(), cancellationToken);
        }
    }

    /// <summary>
    /// Says what a restore of the platform did beyond the data, and what a copy cannot know (reviews R5-C02, R5-C03).
    /// </summary>
    /// <param name="outcome">What the restore did.</param>
    /// <param name="ledger">The record of the erased accounts.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the warnings go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task ReportPlatformRestoreAsync(PlatformRestoreOutcome outcome, string ledger, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        await output.WriteLineAsync($"platform: restored the backup of {outcome.BackupCreatedAt:u}; every sign-in was ended.".AsMemory(), cancellationToken);
        if (outcome.Aside is { } aside)
        {
            await output.WriteLineAsync($"The platform's files that were here are in {aside}.".AsMemory(), cancellationToken);
        }

        if (outcome.DeletionsCancelled.Count > 0)
        {
            await output.WriteLineAsync($"The backup held decided deletions of {string.Join(", ", outcome.DeletionsCancelled)}: they were cancelled and the organizations are suspended. Resume them, or delete them again (one deleted after the backup has no database any more).".AsMemory(), cancellationToken);
        }

        if (outcome.ErasuresKnown)
        {
            await output.WriteLineAsync($"Accounts erased again by the record {ledger}: {outcome.ErasedAgain}.".AsMemory(), cancellationToken);
        }
        else
        {
            await error.WriteLineAsync($"There is no record of erased accounts ({ledger}), and the backup does not know who was erased after {outcome.BackupCreatedAt:u}. If anybody was, their data is back: block those accounts and run anonymize-account for each of them again.".AsMemory(), cancellationToken);
        }

        if (outcome.ErasuresRefused > 0)
        {
            await error.WriteLineAsync($"{outcome.ErasuresRefused} lines of {ledger} are damaged or not sealed by this installation and erased nobody: compare them with your own list of erasures.".AsMemory(), cancellationToken);
        }

        await output.WriteLineAsync($"What else happened after {outcome.BackupCreatedAt:u} the backup does not know: accounts blocked, passwords reset and permissions taken away since are as they were then. Check them before the servers start.".AsMemory(), cancellationToken);
    }

    /// <summary>
    /// Runs <c>rotate-file-key</c> (audit finding DB-12): every owner's files are encrypted again first, then — after one
    /// pause for the running servers to take the new keys — every previous key nothing needs any more is removed. The keys
    /// live in the master alone, so it ends with the word that new backups are needed (review R5-C05).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="choice">The organization's code, <c>platform</c> or <c>--all</c>.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code: 0 when every previous key is removed, else 1.</returns>
    private static async Task<int> RunRotateFileKeyAsync(IServiceProvider services, string choice, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        List<(string Name, Guid? Id)> owners = [];
        var platform = string.Equals(choice, AuditArchives.PlatformTrail, StringComparison.OrdinalIgnoreCase);
        if (platform || choice == "--all")
        {
            owners.Add((AuditArchives.PlatformTrail, null));
        }

        if (!platform)
        {
            if (await ChooseOrganizationsAsync(services, choice, cancellationToken) is not { } organizations)
            {
                return await ReportUnknownAsync(error, choice);
            }

            owners.AddRange(organizations.Select(static o => (o.Code, (Guid?)o.Id)));
        }

        var rotation = services.GetRequiredService<FileKeyRotation>();
        List<(string Name, Guid? Id)> begun = [];
        List<string> changed = [];
        var failed = 0;
        foreach (var owner in owners)
        {
            try
            {
                var report = await rotation.BeginAsync(owner.Id, cancellationToken);
                await output.WriteLineAsync($"{owner.Name}: new key, {report.Rewritten} files encrypted again".AsMemory(), cancellationToken);
                begun.Add(owner);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed++;
                await error.WriteLineAsync($"{owner.Name}: FAILED: {exception.Message}".AsMemory(), cancellationToken);
            }
        }

        if (begun.Count > 0)
        {
            await output.WriteLineAsync("Waiting up to three minutes for the running servers to take the new keys…".AsMemory(), cancellationToken);
        }

        foreach (var (name, id) in begun)
        {
            try
            {
                var report = await rotation.FinishAsync(id, cancellationToken);
                foreach (var failure in report.Failures)
                {
                    await error.WriteLineAsync($"{name}: {failure}".AsMemory(), cancellationToken);
                }

                if (report.Completed)
                {
                    await output.WriteLineAsync($"{name}: every file reads with the new key; the previous one is removed".AsMemory(), cancellationToken);
                    if (id is not null)
                    {
                        changed.Add(name);
                    }

                    continue;
                }

                failed++;
                await error.WriteLineAsync($"{name}: the previous key stays for the files above. Restore or move away those that do not read, then run the command again.".AsMemory(), cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed++;
                await error.WriteLineAsync($"{name}: FAILED: {exception.Message}".AsMemory(), cancellationToken);
            }
        }

        if (begun.Count > 0)
        {
            await output.WriteLineAsync("Make a new backup of the platform now: backup platform. The master database alone holds the new keys, and an earlier backup of it opens no file written since.".AsMemory(), cancellationToken);
        }

        if (changed.Count > 0)
        {
            await output.WriteLineAsync($"Then back up {string.Join(", ", changed)} too (backup CODE): the earlier backups are encrypted with the key that was removed.".AsMemory(), cancellationToken);
        }

        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// Runs an <c>audit-verify</c> command: verifies the chains of trails whole, or accepts one as it is after a break.
    /// A suspended organization's trail is not verified (its database takes no sign-in until it is resumed).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="command">The command: <c>audit-verify TRAIL</c> or <c>audit-verify accept TRAIL --yes</c>.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code: 0 when every trail is whole (or was accepted), else 1.</returns>
    private static async Task<int> RunAuditVerifyAsync(IServiceProvider services, string[] command, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var trails = services.GetRequiredService<AuditTrails>();
        var accept = command.Length == 4;
        var choice = accept ? command[2] : command[1];
        var platform = string.Equals(choice, AuditArchives.PlatformTrail, StringComparison.OrdinalIgnoreCase) || choice == "--all";
        List<Organization> organizations = [];
        if (!string.Equals(choice, AuditArchives.PlatformTrail, StringComparison.OrdinalIgnoreCase))
        {
            if (await ChooseOrganizationsAsync(services, choice, cancellationToken) is not { } chosen)
            {
                return await ReportUnknownAsync(error, choice);
            }

            organizations = chosen;
        }

        var failed = 0;
        if (platform)
        {
            failed += await ReportChainAsync(AuditArchives.PlatformTrail, null, trails, accept, output, error, cancellationToken);
        }

        foreach (var organization in organizations)
        {
            if (!organization.IsActive)
            {
                await error.WriteLineAsync($"{organization.Code}: suspended, not verified (resume it first).".AsMemory(), cancellationToken);
                failed += choice == "--all" ? 0 : 1;
                continue;
            }

            failed += await ReportChainAsync(organization.Code, organization, trails, accept, output, error, cancellationToken);
        }

        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// Verifies or accepts one trail and prints the outcome.
    /// </summary>
    /// <param name="name">The trail's name for the operator.</param>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="trails">The chains of the trails.</param>
    /// <param name="accept">Whether to accept it as it is.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>1 when the trail is broken or could not be verified, else 0.</returns>
    private static async Task<int> ReportChainAsync(string name, Organization? organization, AuditTrails trails, bool accept, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        try
        {
            if (accept)
            {
                var (before, adopted, quarantined, damaged) = await trails.AcceptAsync(organization, cancellationToken);
                var found = before.IsWhole ? "the chain was whole" : $"{before.BreakCount} breaks accepted: {before.Describe()}";
                await output.WriteLineAsync($"{name}: accepted ({found}; {adopted} entries taken into the chain, {quarantined} links of impossible numbers set aside in audit_links_quarantine). The verification starts at its head now.".AsMemory(), cancellationToken);
                if (damaged is not null)
                {
                    await output.WriteLineAsync($"{name}: the damaged copies of its checkpoints were set aside in {damaged}: keep the file as evidence. A new one begins with this acceptance.".AsMemory(), cancellationToken);
                }

                return 0;
            }

            var report = await trails.VerifyAsync(organization, full: true, byOperator: true, cancellationToken);
            if (report.IsWhole)
            {
                await output.WriteLineAsync($"{name}: whole ({report.Checked} links checked, from link {report.Start} to {report.HeadSequence}; {report.Checkpoints} checkpoints).".AsMemory(), cancellationToken);
                return 0;
            }

            await error.WriteLineAsync($"{name}: BROKEN ({report.BreakCount} breaks): {report.Describe()}".AsMemory(), cancellationToken);
            return 1;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await error.WriteLineAsync($"{name}: FAILED: {exception.Message}".AsMemory(), cancellationToken);
            return 1;
        }
    }

    /// <summary>
    /// Runs an <c>outbox</c> command (review R4-Q06): lists, brings back or discards the dead messages of the platform's
    /// database or of organizations'.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="command">The command: <c>outbox dead|retry|discard TRAIL [ID|--all] [--yes]</c>.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> RunOutboxAsync(IServiceProvider services, string[] command, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var action = command[1].ToLowerInvariant();
        if (command[2] == "--all" && action != "dead")
        {
            // Bringing back or discarding names one database: what is dead in one is no reason to touch another.
            await error.WriteLineAsync(Usage.AsMemory(), cancellationToken);
            return 2;
        }

        var outbox = services.GetRequiredService<OutboxAdministration>();
        var platform = string.Equals(command[2], AuditArchives.PlatformTrail, StringComparison.OrdinalIgnoreCase);

        List<Organization> organizations = [];
        if (!platform)
        {
            if (await ChooseOrganizationsAsync(services, command[2], cancellationToken) is not { } chosen)
            {
                return await ReportUnknownAsync(error, command[2]);
            }

            organizations = command[2] == "--all" ? [.. chosen.Where(static o => o.State == OrganizationState.Active)] : chosen;

            // A suspended organization's database refuses the application's role (NOLOGIN) and nothing is delivered there
            // before it is resumed (then the dispatcher delivers what waits, and this command brings the dead back): say so
            // instead of failing to connect.
            if (organizations is [{ State: OrganizationState.Suspended } suspended])
            {
                await error.WriteLineAsync($"The organization {suspended.Code} is suspended: its outbox is read once it is resumed.".AsMemory(), cancellationToken);
                return 1;
            }
        }

        List<(string Trail, Organization? Organization)> trails = [];
        if (platform || command[2] == "--all")
        {
            trails.Add((AuditArchives.PlatformTrail, null));
        }

        trails.AddRange(organizations.Select(static o => (o.Code, (Organization?)o)));
        var failed = 0;
        foreach (var (trail, organization) in trails)
        {
            try
            {
                switch (action)
                {
                    case "dead":
                        var dead = await outbox.ListDeadAsync(organization, cancellationToken);
                        if (dead.Count == 0)
                        {
                            await output.WriteLineAsync($"{trail}: no dead outbox messages".AsMemory(), cancellationToken);
                        }

                        foreach (var message in dead)
                        {
                            await output.WriteLineAsync(Describe(trail, message).AsMemory(), cancellationToken);
                        }

                        break;

                    case "retry":
                        var revived = await outbox.RetryAsync(organization, command[3] == "--all" ? null : Guid.Parse(command[3]), cancellationToken);
                        if (revived.Count == 0)
                        {
                            await error.WriteLineAsync($"{trail}: no dead outbox message {(command[3] == "--all" ? "at all" : command[3])}".AsMemory(), cancellationToken);
                            failed += command[3] == "--all" ? 0 : 1;
                        }

                        foreach (var message in revived)
                        {
                            await output.WriteLineAsync($"{trail}: {message.Id} {message.Type} is due again (a running server delivers it within a minute)".AsMemory(), cancellationToken);
                        }

                        break;

                    default:
                        var id = Guid.Parse(command[3]);
                        if (command.Length == 4)
                        {
                            // Only a dead message is discarded, and only when the operator confirmed it.
                            var known = (await outbox.ListDeadAsync(organization, cancellationToken)).FirstOrDefault(m => m.Id == id);
                            var refusal = known is null
                                ? $"{trail}: no dead outbox message {id}"
                                : $"{Describe(trail, known)}\nIts reactions will never run. Run the command again with --yes to discard it.";
                            await error.WriteLineAsync(refusal.AsMemory(), cancellationToken);
                            failed++;
                            break;
                        }

                        if (await outbox.DiscardAsync(organization, id, cancellationToken) is { } gone)
                        {
                            await output.WriteLineAsync($"{trail}: {gone.Id} {gone.Type} discarded".AsMemory(), cancellationToken);
                        }
                        else
                        {
                            await error.WriteLineAsync($"{trail}: no dead outbox message {id}".AsMemory(), cancellationToken);
                            failed++;
                        }

                        break;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed++;
                await error.WriteLineAsync($"{trail}: FAILED: {exception.Message}".AsMemory(), cancellationToken);
            }
        }

        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// Runs an <c>email</c> command (review R4-W02): lists, brings back or discards the dead e-mails of the queue, or
    /// makes the waiting ones due again (review R4-X05).
    /// </summary>
    /// <param name="email">The tool of the e-mail queue.</param>
    /// <param name="command">The command: <c>email dead|retry|resume|discard [ID|--all] [--yes]</c>.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code: 0 done, 1 no such dead e-mail (or a discard not confirmed).</returns>
    private static async Task<int> RunEmailAsync(EmailAdministration email, string[] command, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        switch (command[1].ToLowerInvariant())
        {
            case "dead":
                var dead = await email.ListDeadAsync(cancellationToken);
                if (dead.Count == 0)
                {
                    await output.WriteLineAsync("No dead e-mails.".AsMemory(), cancellationToken);
                }

                foreach (var message in dead)
                {
                    await output.WriteLineAsync(Describe(message).AsMemory(), cancellationToken);
                }

                if (await email.GetWaitingAsync(cancellationToken) is { Count: > 0 } waiting)
                {
                    await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{waiting.Count} e-mail(s) wait for a later attempt after a failure, the next at {waiting.Next:u}; \"email resume\" makes them due at once.").AsMemory(), cancellationToken);
                }

                return 0;

            case "resume":
                var resumed = await email.ResumeAsync(cancellationToken);
                var report = resumed == 0
                    ? "No e-mail waits for a later attempt; a server pausing after a failure of the mail server opens a new session at its next round."
                    : string.Create(CultureInfo.InvariantCulture, $"{resumed} waiting e-mail(s) are due again: a running server tries them at its next round, usually within a quarter of a minute. One that fails again waits again: the log says why.");
                await output.WriteLineAsync(report.AsMemory(), cancellationToken);
                return 0;

            case "retry":
                var all = command[2] == "--all";
                var revived = await email.RetryAsync(all ? null : Guid.Parse(command[2]), cancellationToken);
                if (revived.Count == 0)
                {
                    await error.WriteLineAsync($"No dead e-mail {(all ? "at all" : command[2])}".AsMemory(), cancellationToken);
                    return all ? 0 : 1;
                }

                foreach (var message in revived)
                {
                    await output.WriteLineAsync($"{message.Id} to {message.RecipientDomain ?? "(unreadable)"} is due again (a running server tries it at its next round, usually within a quarter of a minute)".AsMemory(), cancellationToken);
                }

                return 0;

            default:
                var id = Guid.Parse(command[2]);
                if (command.Length == 3)
                {
                    // Only a dead e-mail is discarded, and only when the operator confirmed it.
                    var known = (await email.ListDeadAsync(cancellationToken)).FirstOrDefault(m => m.Id == id);
                    var refusal = known is null
                        ? $"No dead e-mail {id}"
                        : $"{Describe(known)}\nIt will never be sent. Run the command again with --yes to discard it.";
                    await error.WriteLineAsync(refusal.AsMemory(), cancellationToken);
                    return 1;
                }

                if (await email.DiscardAsync(id, cancellationToken) is not { } gone)
                {
                    await error.WriteLineAsync($"No dead e-mail {id}".AsMemory(), cancellationToken);
                    return 1;
                }

                await output.WriteLineAsync($"{gone.Id} to {gone.RecipientDomain ?? "(unreadable)"} discarded".AsMemory(), cancellationToken);
                return 0;
        }
    }

    /// <summary>
    /// Describes a dead e-mail on one line (the recipient's domain only, never the address or the content).
    /// </summary>
    /// <param name="message">The e-mail.</param>
    /// <returns>The line.</returns>
    private static string Describe(DeadEmail message)
        => string.Create(CultureInfo.InvariantCulture, $"{message.Id} to {message.RecipientDomain ?? "(unreadable)"} queued {message.CreatedAt:u}, dead {message.DeadAt:u} after {message.Attempts} attempts: {message.Error}");

    /// <summary>
    /// Describes a dead message on one line (never its payload).
    /// </summary>
    /// <param name="trail">The database's trail.</param>
    /// <param name="message">The message.</param>
    /// <returns>The line.</returns>
    private static string Describe(string trail, DeadOutboxMessage message)
        => string.Create(CultureInfo.InvariantCulture, $"{trail}: {message.Id} {message.Type} written {message.OccurredAt:u}, dead {message.DeadAt:u} after {message.Attempts} attempts: {message.Error}");

    /// <summary>
    /// Archives one trail and reports it.
    /// </summary>
    /// <param name="trail">The trail's name.</param>
    /// <param name="archive">The archiving.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <returns>0 when done, else 1.</returns>
    private static async Task<int> ReportArchiveAsync(string trail, Func<Task<AuditArchive>> archive, TextWriter output, TextWriter error)
    {
        try
        {
            var done = await archive();
            var nothing = done.HeldBy is null ? $"{trail}: no entry that old" : $"{trail}: nothing was archived";
            await output.WriteLineAsync(done.File is null ? nothing : $"{trail}: {done.Count} entries → {done.File} (SHA-256 {done.Sha256})");
            if (done.HeldBy is { } held)
            {
                // An archive takes the beginning of the chain only: whoever reads the trail must know why older entries stay.
                await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{trail}: {held.Kept} older entries stay: they stand in the chain after the entry {held.Entry} dated {held.OccurredAt.ToUniversalTime():u} (link {held.Sequence}). An archive by a day after that date takes them, once that day has come; a date in the future means a wrong clock or a row somebody inserted"));
            }

            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await error.WriteLineAsync($"{trail}: FAILED: {exception.Message}");
            return 1;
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
    /// <c>platform-key lost [--yes]</c> (review R5-Y01, <see cref="PlatformKeyLoss"/>): the way out of
    /// <c>PlatformKeyMissingException</c> when the key of the platform's files is lost for good. Without <c>--yes</c> it
    /// lists what the lost key encrypted and changes nothing (exit 1 while something would go); with it, under the start's
    /// lock, it moves those files and archives aside, forgets the rows that name them, audits it and creates a new key.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="confirmed">Whether <c>--yes</c> was given.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> RunPlatformKeyLostAsync(IServiceProvider services, bool confirmed, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var loss = services.GetRequiredService<PlatformKeyLoss>();
        var (exists, traces) = await loss.DescribeAsync(cancellationToken);
        if (exists)
        {
            await output.WriteLineAsync("The master database holds the key of the platform's files: nothing is lost, nothing was changed.".AsMemory(), cancellationToken);
            return 0;
        }

        if (!confirmed)
        {
            if (traces.Count == 0)
            {
                await output.WriteLineAsync("The master database holds no key of the platform's files, and nothing encrypted with one was found: the next start creates it.".AsMemory(), cancellationToken);
                return 0;
            }

            await output.WriteLineAsync("The master database holds no key of the platform's files, but these were encrypted with one:".AsMemory(), cancellationToken);
            foreach (var trace in traces)
            {
                await output.WriteLineAsync($"  {trace}".AsMemory(), cancellationToken);
            }

            await error.WriteLineAsync("First try to restore the key: a backup of the master database that holds the row of platform_secrets named 'files' (with the same Data Protection keys), or settings that name the right master database (docs/DEPLOYMENT.md). Only if it is lost for good, stop every server and run \"platform-key lost --yes\": the files and archives are moved aside (not deleted), the profile photos, images and attachments of requests are forgotten and every person uploads a new photo.".AsMemory(), cancellationToken);
            return 1;
        }

        // Under the start's lock: no server starting meanwhile creates a key of its own or writes a platform file.
        await using var held = await services.GetRequiredService<DatabaseInitializer>().HoldStartLockAsync(cancellationToken);
        var report = await loss.DeclareLostAsync(held, cancellationToken);
        await output.WriteLineAsync($"The key of the platform's files was declared lost and a new one created (audited). Files moved to: {report.FilesAside ?? "(none)"}; {report.Archives} audit archives moved to: {report.ArchivesAside ?? "(none)"}; forgotten: {report.Photos} profile photos, {report.Images} images, {report.References} rows of modules (attachments of requests).".AsMemory(), cancellationToken);
        return 0;
    }

    /// <summary>
    /// <c>anonymize-account EMAIL [--yes]</c> (audit finding DB-13; <see cref="AccountAnonymization"/>). Without
    /// <c>--yes</c> it says what would change and changes nothing (exit 1).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="email">The address of the account.</param>
    /// <param name="confirmed">Whether <c>--yes</c> was given.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> RunAnonymizeAccountAsync(IServiceProvider services, string email, bool confirmed, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var outcome = await services.GetRequiredService<AccountAnonymization>().AnonymizeAsync(email, confirmed, cancellationToken);
        if (outcome.Refusal is { } refusal)
        {
            await error.WriteLineAsync(refusal.AsMemory(), cancellationToken);
            return 1;
        }

        foreach (var step in outcome.Steps)
        {
            await output.WriteLineAsync($"  {step}".AsMemory(), cancellationToken);
        }

        if (!confirmed)
        {
            await error.WriteLineAsync("Nothing was changed. This cannot be undone except from a backup: make sure the retention period of this person's data is over, then run the command again with --yes.".AsMemory(), cancellationToken);
            return 1;
        }

        await output.WriteLineAsync($"Done (audited). The data remains in the backups made before until they are deleted; a restore of one erases the account again by the master database or by the record {services.GetRequiredService<ErasureLedger>().File}: keep that file with the backups.".AsMemory(), cancellationToken);
        return 0;
    }

    /// <summary>
    /// <c>grant-administrator EMAIL [--yes]</c> (audit findings TEN-03, TEN-04; <see cref="AdministratorGrants"/>): the way
    /// back into a cabinet nobody can administer. Without <c>--yes</c> it says what would change and changes nothing
    /// (exit 1 while something would).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="email">The address of the account.</param>
    /// <param name="confirmed">Whether <c>--yes</c> was given.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> RunGrantAdministratorAsync(IServiceProvider services, string email, bool confirmed, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var grant = await services.GetRequiredService<AdministratorGrants>().GrantAsync(email, confirmed, cancellationToken);
        if (grant.Refusal is { } refusal)
        {
            await error.WriteLineAsync(refusal.AsMemory(), cancellationToken);
            return 1;
        }

        if (grant.Steps.Count == 0)
        {
            await output.WriteLineAsync("The account is an administrator of the platform already and is not blocked: nothing was changed.".AsMemory(), cancellationToken);
        }

        foreach (var step in grant.Steps)
        {
            await output.WriteLineAsync($"  {step}".AsMemory(), cancellationToken);
        }

        if (grant.Note is { } note)
        {
            await output.WriteLineAsync($"  {note}".AsMemory(), cancellationToken);
        }

        if (grant.Steps.Count == 0)
        {
            return 0;
        }

        if (!confirmed)
        {
            await error.WriteLineAsync("Nothing was changed. An administrator of the platform sees and changes everything in every organization: make sure the account belongs to the right person, then run the command again with --yes.".AsMemory(), cancellationToken);
            return 1;
        }

        await output.WriteLineAsync("Done (audited). Running servers see it within a minute; a person signed in already signs in again.".AsMemory(), cancellationToken);
        return 0;
    }

    /// <summary>
    /// The organization whose key may open an archive <c>audit-archive show</c> reads (review R5-W03): the one the
    /// archive's name gives by its identifier (<see cref="AuditArchives.OwnerOf"/>) in whatever state, so an archive is
    /// read after its organization was renamed (a new code) or while it is being deleted; else the organization of the
    /// code typed; else none, and the platform's key reads it (the archives of a deleted organization are the platform's).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="trail">The code typed, or <c>platform</c>.</param>
    /// <param name="file">The archive: a path or a name.</param>
    /// <param name="error">Where the notes go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or <see langword="null"/> for the platform's key.</returns>
    private static async Task<Organization?> ChooseArchiveOwnerAsync(IServiceProvider services, string trail, string file, TextWriter error, CancellationToken cancellationToken)
    {
        if (string.Equals(trail, AuditArchives.PlatformTrail, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var all = await services.GetRequiredService<OrganizationRegistry>().GetAllAsync(cancellationToken);
        if (AuditArchives.OwnerOf(Path.GetFileName(file)) is { } owner
            && all.FirstOrDefault(o => string.Equals(o.Id.ToString("N", CultureInfo.InvariantCulture), owner, StringComparison.Ordinal)) is { } named)
        {
            if (!string.Equals(named.Code, trail, StringComparison.OrdinalIgnoreCase))
            {
                await error.WriteLineAsync($"The archive's name gives the organization {named.Code} (formerly or otherwise named {trail}): it is read with that organization's key.".AsMemory(), cancellationToken);
            }

            return named;
        }

        if (all.FirstOrDefault(o => string.Equals(o.Code, trail, StringComparison.OrdinalIgnoreCase)) is { } chosen)
        {
            return chosen;
        }

        // A code no organization has any more: its archives were given to the platform when it was deleted (review
        // R5-Q01), so they are read with the platform's key.
        await error.WriteLineAsync($"No organization with the code {trail}: the archive is read with the platform's key (the archives of a deleted organization are the platform's).".AsMemory(), cancellationToken);
        return null;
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

    /// <summary>
    /// Logs a command that failed with an exception.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    /// <param name="command">The command's name (its arguments may name files).</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The operator command {Command} failed")]
    private static partial void LogCommandFailed(ILogger logger, Exception exception, string command);

    /// <summary>
    /// The registrations of the stopping signals, given back together.
    /// </summary>
    /// <param name="registrations">The registrations.</param>
    private sealed class Registrations(List<PosixSignalRegistration> registrations) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            foreach (var registration in registrations)
            {
                registration.Dispose();
            }
        }
    }
}
