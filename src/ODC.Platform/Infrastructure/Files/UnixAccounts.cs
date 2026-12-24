using System.Runtime.InteropServices;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The accounts of the machine on Unix: who owns a file or a folder and whom the process runs as. Windows has no owner in
/// this sense (access lists decide), so nothing is told there.
/// </summary>
public static class UnixAccounts
{
    /// <summary>
    /// The user identifier of root.
    /// </summary>
    public const uint Root = 0;

    /// <summary>
    /// Gives the owner of a file or a folder (a link is followed).
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>Its owner's user identifier, or <see langword="null"/> when it does not exist, cannot be read or on
    /// Windows.</returns>
    public static uint? OwnerOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (OperatingSystem.IsWindows() || !Path.Exists(path))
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
    /// Gives the effective user identifier of the process.
    /// </summary>
    /// <returns>The identifier, or <see langword="null"/> on Windows or when it cannot be told.</returns>
    public static uint? Current()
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
