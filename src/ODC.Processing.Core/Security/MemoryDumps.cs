using System.Runtime.InteropServices;

namespace ODC.Processing.Core.Security;

/// <summary>
/// Keeps the memory of a process out of files. A process that ends abnormally (an abort, a fault of a native library) may
/// have its memory written to a file by the system, with every secret it holds: connection strings, keys, the files of
/// people under way. A limit of the file's size (<c>LimitCORE=0</c> of systemd, <c>ulimit -c 0</c> of a container) does not
/// stop a system that hands the memory to a program (<c>core_pattern</c> beginning with a pipe: WSL, apport), so the process
/// itself says that it is not to be dumped (security test of 2026-12-28, W4A-02: eleven such files of 151 MB each, with
/// passwords and private keys in them, after starts that failed). The same flag keeps another process of the same account
/// from attaching to this one. Linux only; elsewhere nothing is done.
/// </summary>
public static class MemoryDumps
{
    /// <summary>
    /// The environment variable that leaves the dumps on when it says <c>true</c>: for whoever examines a crash and knows
    /// what the file will hold.
    /// </summary>
    public const string AllowVariable = "ODC_ALLOW_MEMORY_DUMPS";

    /// <summary>
    /// <c>PR_GET_DUMPABLE</c> of <c>prctl(2)</c>.
    /// </summary>
    private const int GetDumpable = 3;

    /// <summary>
    /// <c>PR_SET_DUMPABLE</c> of <c>prctl(2)</c>.
    /// </summary>
    private const int SetDumpable = 4;

    /// <summary>
    /// Tells the system not to write this process's memory to a file. Called first thing at the start, before a secret is
    /// read. A program this process starts decides for itself again.
    /// </summary>
    /// <param name="allow">The value of <see cref="AllowVariable"/>.</param>
    /// <returns>Whether the dumps are off now.</returns>
    public static bool Disable(string? allow)
    {
        if (!OperatingSystem.IsLinux() || string.Equals(allow, "true", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            return Native.Prctl(SetDumpable, 0, 0, 0, 0) == 0;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            // A system without that C library: the limits of the service manager are all there is.
            return false;
        }
    }

    /// <summary>
    /// Whether the system would refuse to dump this process now.
    /// </summary>
    /// <returns>The answer, or <see langword="null"/> where the question cannot be asked.</returns>
    public static bool? AreDisabled()
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        try
        {
            return Native.Prctl(GetDumpable, 0, 0, 0, 0) == 0;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// The function of the C library. Declared with <see cref="DllImportAttribute"/>: the source-generated
    /// <c>LibraryImport</c> needs unsafe code, which this project does not allow.
    /// </summary>
    private static class Native
    {
        /// <summary>
        /// An operation on the calling process (<c>prctl(2)</c>).
        /// </summary>
        /// <param name="option">The operation.</param>
        /// <param name="second">Its first argument.</param>
        /// <param name="third">Its second argument: none of the operations here has one.</param>
        /// <param name="fourth">Its third argument, likewise unused.</param>
        /// <param name="fifth">Its fourth argument, the last the function takes.</param>
        /// <returns>The answer of the operation, or -1 on failure.</returns>
        [DllImport("libc", EntryPoint = "prctl", SetLastError = true)]
        public static extern int Prctl(int option, nuint second, nuint third, nuint fourth, nuint fifth);
    }
}
