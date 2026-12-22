using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Runs the PostgreSQL tools of the backups (<c>pg_dump</c>, <c>pg_restore</c>): with a clean environment, the password
/// never on the command line, the transport of the connection it works for, and killed when its work fails or is cancelled.
/// </summary>
/// <param name="admin">Tells the server's version.</param>
/// <param name="options">The settings (where the tools are).</param>
/// <param name="databaseOptions">The settings of the server (the oldest release the operator trusts).</param>
/// <param name="logger">The logger.</param>
public sealed partial class PostgresTools(OrganizationDatabaseAdmin admin, IOptions<OrganizationOptions> options, IOptions<DatabaseOptions> databaseOptions, ILogger<PostgresTools> logger)
{
    /// <summary>
    /// The variables of the server's environment a PostgreSQL tool inherits; everything else (the server's own secrets,
    /// a <c>PGPASSFILE</c> or <c>PGSERVICE</c> pointing elsewhere) stays out of the child process.
    /// </summary>
    private static readonly string[] InheritedVariables = ["PATH", "SystemRoot", "TEMP", "TMP", "LANG", "LD_LIBRARY_PATH"];

    /// <summary>
    /// Checks a PostgreSQL tool before anything is changed (audit finding DB-03): one of an older major release than the
    /// server's is refused here, with what to install, and one without the known security fixes is a warning.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The tool cannot work with the server.</exception>
    public async Task CheckAsync(string tool, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(ExecutableOf(tool)) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("--version");
        Inherit(start);
        string output;
        using (var process = Process.Start(start) ?? throw new InvalidOperationException($"{tool} did not start."))
        {
            var errors = process.StandardError.ReadToEndAsync(cancellationToken);
            output = string.Empty;
            await StopOnFailureAsync(process, async () =>
            {
                output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
                await errors;
                await process.WaitForExitAsync(cancellationToken);
            });
        }

        var version = PostgresReleases.OfTool(output) ?? throw new InvalidOperationException($"{tool} --version told no version of PostgreSQL: {output.Trim()}");
        if (PostgresReleases.ToolRefusalOf(tool, version, await admin.ReadServerVersionAsync(cancellationToken)) is { } refusal)
        {
            throw new InvalidOperationException(refusal);
        }

        if (PostgresReleases.WarningOf(tool, version, databaseOptions.Value.MinimumServerVersion) is { } warning)
        {
            LogOutdatedTool(logger, warning);
        }
    }

    /// <summary>
    /// Dumps a database in the custom format, without owners and privileges.
    /// </summary>
    /// <param name="connectionString">The connection (the database's owner).</param>
    /// <param name="name">What is dumped, for the failure.</param>
    /// <param name="arguments">Further arguments.</param>
    /// <param name="consume">Reads the dump to its end.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When <c>pg_dump</c> failed.</exception>
    public async Task DumpAsync(string connectionString, string name, IEnumerable<string> arguments, Func<Stream, Task> consume, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consume);
        using var dump = Start("pg_dump", connectionString, ["--format=custom", "--no-owner", "--no-privileges", .. arguments], redirectInput: false);
        var errors = dump.StandardError.ReadToEndAsync(cancellationToken);
        await StopOnFailureAsync(dump, async () =>
        {
            await consume(dump.StandardOutput.BaseStream);
            await dump.WaitForExitAsync(cancellationToken);
        });
        if (dump.ExitCode != 0)
        {
            throw new InvalidOperationException($"pg_dump of {name} failed: {(await errors).Trim()}");
        }
    }

    /// <summary>
    /// Restores a dump into a database, everything owned by the account of the connection.
    /// </summary>
    /// <param name="connectionString">The connection (the database's owner); its database is the target.</param>
    /// <param name="name">What is restored, for the failure.</param>
    /// <param name="arguments">Further arguments.</param>
    /// <param name="dump">The dump.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When <c>pg_restore</c> failed.</exception>
    public async Task RestoreAsync(string connectionString, string name, IEnumerable<string> arguments, Stream dump, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dump);
        var database = new NpgsqlConnectionStringBuilder(connectionString).Database;
        using var restore = Start("pg_restore", connectionString, ["--no-owner", "--no-privileges", "--exit-on-error", "--dbname=" + database, .. arguments], redirectInput: true);
        var errors = restore.StandardError.ReadToEndAsync(cancellationToken);
        await StopOnFailureAsync(restore, async () =>
        {
            try
            {
                await dump.CopyToAsync(restore.StandardInput.BaseStream, cancellationToken);
                restore.StandardInput.Close();
            }
            catch (IOException) when (restore.HasExited)
            {
                // It gave up before it read everything: its exit code and its words say why.
            }

            await restore.WaitForExitAsync(cancellationToken);
        });
        if (restore.ExitCode != 0)
        {
            throw new InvalidOperationException($"pg_restore of {name} failed: {(await errors).Trim()}");
        }
    }

    /// <summary>
    /// Logs a PostgreSQL tool without the known security fixes (audit finding DB-03).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="problem">What is wrong.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Problem}")]
    private static partial void LogOutdatedTool(ILogger logger, string problem);

    /// <summary>
    /// Leaves a tool only the variables it may inherit (<see cref="InheritedVariables"/>).
    /// </summary>
    /// <param name="start">How the tool is started.</param>
    private static void Inherit(ProcessStartInfo start)
    {
        start.Environment.Clear();
        foreach (var name in InheritedVariables)
        {
            if (Environment.GetEnvironmentVariable(name) is { } value)
            {
                start.Environment[name] = value;
            }
        }
    }

    /// <summary>
    /// Runs the work of a tool's process and kills the process with its children when the work fails or is cancelled,
    /// so a cancelled backup leaves no <c>pg_dump</c> behind holding a connection.
    /// </summary>
    /// <param name="process">The process.</param>
    /// <param name="work">The work.</param>
    /// <returns>A task.</returns>
    private static async Task StopOnFailureAsync(Process process, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It has exited already.
            }

            throw;
        }
    }

    /// <summary>
    /// The file of a PostgreSQL tool.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <returns>Its path (<see cref="OrganizationOptions.PostgresTools"/>), or its name when the system's path finds it.</returns>
    private string ExecutableOf(string tool)
        => string.IsNullOrWhiteSpace(options.Value.PostgresTools) ? tool : Path.Combine(options.Value.PostgresTools, OperatingSystem.IsWindows() ? tool + ".exe" : tool);

    /// <summary>
    /// Starts a PostgreSQL tool with a connection (the password goes through the environment, never the command line) and
    /// a clean environment.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="connectionString">The connection.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="redirectInput">Whether the tool reads the standard input.</param>
    /// <returns>The process.</returns>
    private Process Start(string tool, string connectionString, IEnumerable<string> arguments, bool redirectInput)
    {
        var connection = new NpgsqlConnectionStringBuilder(connectionString);
        var start = new ProcessStartInfo(ExecutableOf(tool))
        {
            RedirectStandardOutput = !redirectInput,
            RedirectStandardError = true,
            RedirectStandardInput = redirectInput,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Inherit(start);
        start.Environment["PGHOST"] = connection.Host;
        start.Environment["PGPORT"] = connection.Port.ToString(CultureInfo.InvariantCulture);
        start.Environment["PGUSER"] = connection.Username;
        start.Environment["PGPASSWORD"] = connection.Password;
        start.Environment["PGDATABASE"] = connection.Database;
        foreach (var (name, value) in DatabaseTransport.ToolEnvironment(connection, Environment.GetEnvironmentVariable))
        {
            start.Environment[name] = value;
        }

        return Process.Start(start) ?? throw new InvalidOperationException($"{tool} did not start.");
    }
}
