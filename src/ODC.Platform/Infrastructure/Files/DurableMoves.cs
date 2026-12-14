using System.Runtime.InteropServices;
using System.Text;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Renames that survive a power failure (review R5-V06). A file flushed to the disk and renamed is safe only once the
/// folder's new entry is on the disk too: until then a crash may bring back the old name — an audit archive under the
/// name of a key the deletion already removed, a backup folder still called <c>.tmp</c>. Every rename here is followed by
/// a synchronization of the folders it changed: on Unix the folder is opened read-only as a folder and <c>fsync</c>ed
/// through the C library's own <c>open</c>, <c>fsync</c> and <c>close</c> (review R5-Y07 = R7-Y06: the runtime's shim
/// <c>libSystem.Native</c> is no public interface and may change with any release), with the flags of the system and
/// processor it runs on (<see cref="DirectoryOpenFlags"/>); on Windows nothing is needed (NTFS journals its metadata, and
/// a folder cannot be flushed there).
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
        var descriptor = Native.Open(path, DirectoryOpenFlags());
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
    /// The flags <c>open</c> takes to open a folder for reading (<c>O_RDONLY | O_DIRECTORY | O_CLOEXEC</c>) on this system
    /// and processor: the C library's values differ — Linux keeps <c>O_DIRECTORY</c> at <c>0x10000</c> on x86 and
    /// <c>0x4000</c> on ARM, macOS and FreeBSD have their own. <c>O_DIRECTORY</c> makes a path that is no folder fail
    /// (<c>ENOTDIR</c>) instead of synchronizing a file of that name; <c>O_CLOEXEC</c> keeps the descriptor from a child
    /// process (<c>pg_dump</c>) started meanwhile. On another system only <c>O_RDONLY</c> (0, the same everywhere).
    /// </summary>
    /// <returns>The flags.</returns>
    internal static int DirectoryOpenFlags()
    {
        if (OperatingSystem.IsLinux())
        {
            return RuntimeInformation.ProcessArchitecture is Architecture.Arm or Architecture.Arm64 or Architecture.Armv6
                ? 0x4000 | 0x80000
                : 0x10000 | 0x80000;
        }

        if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS() || OperatingSystem.IsMacCatalyst())
        {
            return 0x100000 | 0x1000000;
        }

        return OperatingSystem.IsFreeBSD() ? 0x20000 | 0x100000 : 0;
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
    /// The functions of the C library (<c>libc</c>: the runtime finds <c>libc.so.6</c> on Linux and the system''s library
    /// on macOS). Declared with <see cref="DllImportAttribute"/>: the source-generated <c>LibraryImport</c> needs unsafe
    /// code, which this project does not allow, and these signatures are blittable but for the path''s bytes.
    /// </summary>
    private static class Native
    {
        /// <summary>
        /// Opens a file or folder (<c>open(2)</c>; no file is created, so the mode a created file takes is left out).
        /// </summary>
        /// <param name="path">The path in UTF-8, ending with a zero byte.</param>
        /// <param name="flags">The C library''s flags.</param>
        /// <returns>The descriptor, or -1 on failure.</returns>
        [DllImport("libc", EntryPoint = "open", SetLastError = true)]
        public static extern int Open(byte[] path, int flags);

        /// <summary>
        /// Writes what the system holds of a file or folder to the disk (<c>fsync(2)</c>).
        /// </summary>
        /// <param name="descriptor">The descriptor.</param>
        /// <returns>0 on success.</returns>
        [DllImport("libc", EntryPoint = "fsync", SetLastError = true)]
        public static extern int FSync(int descriptor);

        /// <summary>
        /// Closes a descriptor (<c>close(2)</c>).
        /// </summary>
        /// <param name="descriptor">The descriptor.</param>
        /// <returns>0 on success.</returns>
        [DllImport("libc", EntryPoint = "close", SetLastError = true)]
        public static extern int Close(int descriptor);
    }
}
