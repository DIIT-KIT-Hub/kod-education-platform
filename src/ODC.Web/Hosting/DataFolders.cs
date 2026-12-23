using System.Runtime.InteropServices;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Web.Logging;

namespace ODC.Web.Hosting;

/// <summary>
/// The data folders of the cabinet (<c>App_Data</c> with the keys, the trust list and the IIT store; the private files;
/// the backups and audit archives; the log) belong to the account of the service. On Unix the start and every operator
/// command refuse to run as another account while one of those folders that exists belongs to someone else (review
/// R5-T04): what the process would write there — keys, files, backups, archives, logs — would belong to the wrong
/// account and stay unreadable for the service, or the service, started as the wrong account, would fail on the first
/// file it cannot read. A deployment that shares the folders through a group on purpose says so with
/// <c>ODC_ALLOW_OTHER_ACCOUNT=true</c>. The start warns of a folder every account of the machine reads or writes (audit
/// finding OPS-04). Windows has no owner in this sense (access lists decide) and is not checked.
/// </summary>
internal static partial class DataFolders
{
    /// <summary>
    /// The variable that lets the process run as another account than the owner of the data folders.
    /// </summary>
    public const string AllowVariable = "ODC_ALLOW_OTHER_ACCOUNT";

    /// <summary>
    /// The folders that hold the cabinet's data, whether they exist yet or not.
    /// </summary>
    /// <param name="services">The application's services (built).</param>
    /// <returns>The full paths.</returns>
    public static IReadOnlyList<string> Of(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var environment = services.GetRequiredService<IHostEnvironment>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var logs = configuration.GetSection(LoggingOptions.SectionName).Get<LoggingOptions>() ?? new LoggingOptions();
        var logFolder = Path.GetDirectoryName(Path.GetFullPath(logs.FilePath, environment.ContentRootPath));
        string[] folders =
        [
            Path.GetFullPath("App_Data", environment.ContentRootPath),
            StorageOptions.RootOf(services.GetRequiredService<IOptions<StorageOptions>>().Value, environment),
            Path.GetFullPath(services.GetRequiredService<IOptions<OrganizationOptions>>().Value.BackupRoot, environment.ContentRootPath),
            .. logFolder is null ? Array.Empty<string>() : [logFolder],
        ];
        return [.. folders.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Why the process must not run under this account: a data folder that exists belongs to another account.
    /// </summary>
    /// <param name="folders">The data folders with their owners (<see langword="null"/>: missing or unknown).</param>
    /// <param name="account">The account of the process (its effective user identifier), or <see langword="null"/> when
    /// it cannot be told.</param>
    /// <param name="allowOther">The value of <see cref="AllowVariable"/>.</param>
    /// <returns>The reason to refuse, or <see langword="null"/> when the process may run.</returns>
    public static string? RefuseOwner(IEnumerable<(string Folder, uint? Owner)> folders, uint? account, string? allowOther)
    {
        ArgumentNullException.ThrowIfNull(folders);
        if (account is not { } me || string.Equals(allowOther, "true", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var foreign = folders.Where(f => f.Owner is { } owner && owner != me).ToList();
        if (foreign.Count == 0)
        {
            return null;
        }

        var list = string.Join(", ", foreign.Select(static f => $"{f.Folder} (uid {f.Owner})"));
        return $"The data folders belong to another account than this process (uid {me}): {list}. Run the service and the operator commands as the account that owns them (for example sudo -u odc dotnet ODC.Web.dll …), or give the folders to the service's account (chown -R). Files written by another account would stay unreadable for the service. A deployment that shares the folders through a group on purpose may set {AllowVariable}=true.";
    }

    /// <summary>
    /// Checks the data folders of the application on Unix.
    /// </summary>
    /// <param name="services">The application's services (built).</param>
    /// <returns>The reason to refuse, or <see langword="null"/> when the process may run.</returns>
    public static string? Check(IServiceProvider services)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        return RefuseOwner(Of(services).Select(static f => (f, OwnerOf(f))), CurrentAccount(), Environment.GetEnvironmentVariable(AllowVariable));
    }

    /// <summary>
    /// Warns of the data folders any account of the machine reads or writes (Unix): the files with secrets are encrypted,
    /// but the log, the names of the files and the backups are nobody else's business, and who may write there replaces
    /// what the cabinet reads.
    /// </summary>
    /// <param name="services">The application's services (built).</param>
    public static void WarnOpen(IServiceProvider services)
    {
        var open = Of(services).Where(IsOpenToOthers).ToList();
        if (open.Count > 0)
        {
            LogOpen(services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DataFolders)), string.Join(", ", open));
        }
    }

    /// <summary>
    /// Tells whether accounts other than the owner and the group read or write a folder on Unix: its own mode lets them, and
    /// no folder above it keeps them out.
    /// </summary>
    /// <param name="path">The folder.</param>
    /// <returns><see langword="true"/> when they do; <see langword="false"/> also when it does not exist, cannot be told or
    /// on Windows.</returns>
    public static bool IsOpenToOthers(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (OperatingSystem.IsWindows() || !Directory.Exists(path))
        {
            return false;
        }

        try
        {
            var folder = new DirectoryInfo(Directory.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path);
            for (var above = folder.Parent; above is not null; above = above.Parent)
            {
                if ((File.GetUnixFileMode(above.FullName) & UnixFileMode.OtherExecute) == UnixFileMode.None)
                {
                    return false;
                }
            }

            return (File.GetUnixFileMode(folder.FullName) & (UnixFileMode.OtherRead | UnixFileMode.OtherWrite)) != UnixFileMode.None;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Gives the owner of a folder on Unix.
    /// </summary>
    /// <param name="path">The folder.</param>
    /// <returns>Its owner's user identifier, or <see langword="null"/> when it does not exist or cannot be read.</returns>
    public static uint? OwnerOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (OperatingSystem.IsWindows() || !Directory.Exists(path))
        {
            return null;
        }

        try
        {
            // The path as the native side reads it: UTF-8 ending with a zero byte.
            return Native.Stat(System.Text.Encoding.UTF8.GetBytes(path + "\0"), out var status) == 0 ? status.Uid : null;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gives the effective user identifier of the process on Unix.
    /// </summary>
    /// <returns>The identifier, or <see langword="null"/> on Windows or when it cannot be told.</returns>
    public static uint? CurrentAccount()
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return Native.GetEffectiveUserId();
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Logs the data folders open to every account.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="folders">The folders.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Every account of this machine may read or write these data folders: {Folders}. Give them to the service's account alone (chmod 700; docs/DEPLOYMENT.md)")]
    private static partial void LogOpen(ILogger logger, string folders);

    /// <summary>
    /// The beginning of the runtime's <c>FileStatus</c> (flags, mode, owner, group), in a block larger than the whole
    /// structure the shim writes.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Size = 512)]
    private struct FileStatus
    {
        /// <summary>
        /// The flags of the status.
        /// </summary>
        public int Flags;

        /// <summary>
        /// The mode.
        /// </summary>
        public int Mode;

        /// <summary>
        /// The owner's user identifier.
        /// </summary>
        public uint Uid;

        /// <summary>
        /// The group identifier.
        /// </summary>
        public uint Gid;
    }

    /// <summary>
    /// The functions of the runtime's own native shim (<c>libSystem.Native</c>, shipped with .NET on every Unix): the same
    /// on Linux and macOS and every processor, unlike the layout of the C library's <c>struct stat</c>.
    /// </summary>
    private static class Native
    {
        /// <summary>
        /// Reads the status of a file (<c>SystemNative_Stat</c>).
        /// </summary>
        /// <param name="path">The path in UTF-8, ending with a zero byte.</param>
        /// <param name="status">The status.</param>
        /// <returns>0 on success.</returns>
        [DllImport("libSystem.Native", EntryPoint = "SystemNative_Stat", SetLastError = true)]
        public static extern int Stat(byte[] path, out FileStatus status);

        /// <summary>
        /// Gives the effective user identifier (<c>SystemNative_GetEUid</c>).
        /// </summary>
        /// <returns>The identifier.</returns>
        [DllImport("libSystem.Native", EntryPoint = "SystemNative_GetEUid")]
        public static extern uint GetEffectiveUserId();
    }
}
