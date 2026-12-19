using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Renames and new folders that survive a power failure (review R5-V06). A file flushed to the disk and renamed is safe only once the
/// folder's new entry is on the disk too: until then a crash may bring back the old name — an audit archive under the
/// name of a key the deletion already removed, a backup folder still called <c>.tmp</c>. Every rename here is followed by
/// a synchronization of the folders it changed: on Unix the folder is opened read-only as a folder and <c>fsync</c>ed
/// through the C library's own <c>open</c>, <c>fsync</c> and <c>close</c> (review R5-Y07 = R7-Y06: the runtime's shim
/// <c>libSystem.Native</c> is no public interface and may change with any release), with the flags of the system and
/// processor it runs on (<see cref="DirectoryOpenFlags"/>). On Windows — a developer's machine; the cabinet is deployed on
/// Linux (docs/DEPLOYMENT.md) — the folders are not synchronized, and the promise is weaker (review R5-Y07): the journal of
/// NTFS keeps a folder consistent, with the old name or the new one and never half of either, but it reaches the disk a
/// little later, so a power failure right after a rename may still bring the old name back. A folder is new the same way: its own entry is in its parent
/// (<see cref="CreatePrivateFolder"/>), and a whole tree written by a library that flushes nothing is made durable before
/// it takes its place (<see cref="SyncTree"/>).
/// </summary>
internal static class DurableMoves
{
    /// <summary>
    /// The error number of a call a signal interrupted (<c>EINTR</c>, the same on every Unix): it is made again.
    /// </summary>
    private const int Interrupted = 4;

    /// <summary>
    /// Creates a folder only the server's account may enter (<c>0700</c> on Unix; on Windows it inherits the access rules
    /// of its parent, which the operator restricts) with the folders above it that are missing, and writes the entry of
    /// each new one to the disk: files synchronized inside a folder whose own name is lost are lost with it.
    /// </summary>
    /// <param name="folder">The folder (nothing is done when it exists).</param>
    public static void CreatePrivateFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            return;
        }

        var parents = ParentsOfNew(folder);
        Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        foreach (var parent in parents)
        {
            Sync(parent);
        }
    }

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
    /// Writes every file of a folder and the entries of every folder in it to the disk (files another component wrote
    /// without flushing them: an archive unpacked, with the permissions the archive kept — a file may be read-only, review
    /// R5-A02). Whatever cannot be written to the disk is an error.
    /// </summary>
    /// <param name="folder">The folder.</param>
    public static void SyncTree(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            SyncFile(file);
        }

        foreach (var inner in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories))
        {
            Sync(inner);
        }

        Sync(folder);
    }

    /// <summary>
    /// Writes a folder's entries (names created, renamed or removed in it) to the disk. Nothing on Windows (see the class).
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
        var (descriptor, refused) = Repeat(() => Native.Open(path, DirectoryOpenFlags()));
        if (descriptor < 0)
        {
            throw new IOException($"The folder {folder} cannot be opened to write its entries to the disk (error {refused}).");
        }

        try
        {
            var (result, error) = Repeat(() => Native.FSync(descriptor));
            if (result != 0 && !IsUnsupported(error))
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
    /// Whether an error of <c>fsync</c> says that the file system does not synchronize folders at all: nothing more can be
    /// done there, and the rename itself succeeded. <c>EINVAL</c> (22) is the documented answer; network and user space
    /// file systems (a mounted share is the usual place of the backups) also answer <c>EBADF</c> (9: no synchronization of
    /// a descriptor opened for reading) or <c>ENOTSUP</c>/<c>EOPNOTSUPP</c> (95 on Linux, 45 and 102 on macOS, 45 on
    /// FreeBSD). Everything else — <c>EIO</c>, a full disk — is a failure.
    /// </summary>
    /// <param name="error">The error number.</param>
    /// <returns><see langword="true"/> when the file system cannot do it.</returns>
    internal static bool IsUnsupported(int error)
        => error is 22 or 9 || (OperatingSystem.IsLinux() ? error == 95 : error is 45 or 102);

    /// <summary>
    /// The folders that get a new entry when a folder is created: the parent of each missing one, from the innermost up to
    /// the first that exists.
    /// </summary>
    /// <param name="folder">The folder to create.</param>
    /// <returns>The parents (none when the folder exists).</returns>
    internal static List<string> ParentsOfNew(string folder)
    {
        List<string> parents = [];
        var current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        while (!Directory.Exists(current) && Path.GetDirectoryName(current) is { } parent)
        {
            parents.Add(parent);
            current = parent;
        }

        return parents;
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
    /// Writes a file's content to the disk, read-only or not (review R5-A02: a read-only file ended a restore at its last
    /// step). Windows flushes only a handle opened for writing, so the file's read-only attribute is taken away for the
    /// moment and given back.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <exception cref="IOException">When the content cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">When the file cannot be opened at all.</exception>
    private static void SyncFile(string file)
    {
        var attributes = OperatingSystem.IsWindows() ? File.GetAttributes(file) : default;
        var readOnly = attributes.HasFlag(FileAttributes.ReadOnly);
        if (readOnly)
        {
            File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
        }

        try
        {
            using var handle = OpenToFlush(file);
            RandomAccess.FlushToDisk(handle);
        }
        finally
        {
            if (readOnly)
            {
                File.SetAttributes(file, attributes);
            }
        }
    }

    /// <summary>
    /// Opens a file to flush it: for writing, the stronger request (a mounted share may take the flush of a descriptor
    /// opened for reading for nothing), and on Unix for reading where the file's permissions refuse it — <c>fsync</c>
    /// writes the file there whatever the descriptor was opened for.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The open file.</returns>
    private static SafeFileHandle OpenToFlush(string file)
    {
        try
        {
            return File.OpenHandle(file, FileMode.Open, FileAccess.Write, FileShare.Read);
        }
        catch (UnauthorizedAccessException) when (!OperatingSystem.IsWindows())
        {
            return File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
    }

    /// <summary>
    /// Makes a system call again while a signal interrupts it.
    /// </summary>
    /// <param name="call">The call (negative: failed).</param>
    /// <returns>Its result and, when it failed, the error number.</returns>
    private static (int Result, int Error) Repeat(Func<int> call)
    {
        while (true)
        {
            var result = call();
            var error = result < 0 ? Marshal.GetLastPInvokeError() : 0;
            if (error != Interrupted)
            {
                return (result, error);
            }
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
