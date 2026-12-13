using System.Runtime.InteropServices;
using System.Text;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Renames that survive a power failure (review R5-V06). A file flushed to the disk and renamed is safe only once the
/// folder's new entry is on the disk too: until then a crash may bring back the old name — an audit archive under the
/// name of a key the deletion already removed, a backup folder still called <c>.tmp</c>. Every rename here is followed by
/// a synchronization of the folders it changed: on Unix the folder is opened read-only and <c>fsync</c>ed (through the
/// runtime's own native shim <c>libSystem.Native</c>, the same on every Unix and processor); on Windows nothing is
/// needed (NTFS journals its metadata, and a folder cannot be flushed there).
/// </summary>
internal static class DurableMoves
{
    /// <summary>
    /// The error number of a file system that cannot synchronize a folder (<c>EINVAL</c>, the same on Linux and macOS):
    /// nothing more can be done there, and the rename itself succeeded.
    /// </summary>
    private const int Unsupported = 22;

    /// <summary>
    /// Renames a file and synchronizes the folders it left and entered.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="target">Its new name.</param>
    /// <param name="overwrite">Whether a file of the new name is replaced.</param>
    public static void MoveFile(string source, string target, bool overwrite = false)
    {
        File.Move(source, target, overwrite);
        SyncParentsOf(source, target);
    }

    /// <summary>
    /// Renames a folder and synchronizes the folders it left and entered.
    /// </summary>
    /// <param name="source">The folder.</param>
    /// <param name="target">Its new name.</param>
    public static void MoveFolder(string source, string target)
    {
        Directory.Move(source, target);
        SyncParentsOf(source, target);
    }

    /// <summary>
    /// Writes a folder's entries (names created, renamed or removed in it) to the disk. Nothing on Windows.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <exception cref="IOException">When the folder cannot be opened or synchronized.</exception>
    public static void Sync(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Encoding.UTF8.GetBytes(Path.GetFullPath(folder) + "\0");
        var descriptor = Native.Open(path, Native.ReadOnly | Native.CloseOnExec, 0);
        if (descriptor < 0)
        {
            throw new IOException($"The folder {folder} cannot be opened to write its entries to the disk (error {Marshal.GetLastPInvokeError()}).");
        }

        try
        {
            if (Native.FSync(descriptor) != 0 && Marshal.GetLastPInvokeError() is var error && error != Unsupported)
            {
                throw new IOException($"The entries of the folder {folder} cannot be written to the disk (error {error}).");
            }
        }
        finally
        {
            _ = Native.Close(descriptor);
        }
    }

    /// <summary>
    /// Synchronizes the folder a rename left and the one it entered (once when they are the same).
    /// </summary>
    /// <param name="source">The former path.</param>
    /// <param name="target">The new path.</param>
    private static void SyncParentsOf(string source, string target)
    {
        var entered = Path.GetDirectoryName(Path.GetFullPath(target));
        var left = Path.GetDirectoryName(Path.GetFullPath(source));
        if (entered is not null)
        {
            Sync(entered);
        }

        if (left is not null && !string.Equals(left, entered, StringComparison.Ordinal))
        {
            Sync(left);
        }
    }

    /// <summary>
    /// The functions of the runtime's own native shim (<c>libSystem.Native</c>, shipped with .NET on every Unix), which
    /// take the runtime's own flags whatever the C library's values are.
    /// </summary>
    private static class Native
    {
        /// <summary>
        /// The shim's flag to open for reading only (<c>PAL_O_RDONLY</c>).
        /// </summary>
        public const int ReadOnly = 0x0000;

        /// <summary>
        /// The shim's flag to close the descriptor in a child process (<c>PAL_O_CLOEXEC</c>).
        /// </summary>
        public const int CloseOnExec = 0x0010;

        /// <summary>
        /// Opens a file or folder (<c>SystemNative_Open</c>).
        /// </summary>
        /// <param name="path">The path in UTF-8, ending with a zero byte.</param>
        /// <param name="flags">The shim's flags.</param>
        /// <param name="mode">The mode of a created file (none here).</param>
        /// <returns>The descriptor, or a negative value on failure.</returns>
        [DllImport("libSystem.Native", EntryPoint = "SystemNative_Open", SetLastError = true)]
        public static extern nint Open(byte[] path, int flags, int mode);

        /// <summary>
        /// Writes what the system holds of a file or folder to the disk (<c>SystemNative_FSync</c>).
        /// </summary>
        /// <param name="descriptor">The descriptor.</param>
        /// <returns>0 on success.</returns>
        [DllImport("libSystem.Native", EntryPoint = "SystemNative_FSync", SetLastError = true)]
        public static extern int FSync(nint descriptor);

        /// <summary>
        /// Closes a descriptor (<c>SystemNative_Close</c>).
        /// </summary>
        /// <param name="descriptor">The descriptor.</param>
        /// <returns>0 on success.</returns>
        [DllImport("libSystem.Native", EntryPoint = "SystemNative_Close", SetLastError = true)]
        public static extern int Close(nint descriptor);
    }
}
