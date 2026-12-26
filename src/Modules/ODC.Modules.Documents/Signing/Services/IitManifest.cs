using System.Collections.Frozen;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The SHA-256 of every file of the IIT library this version was checked with (review R3-N06/I12):
/// <c>src/ODC.Web/Native/iit/manifest.json</c>, built into this assembly, so a file swapped on the server cannot bring
/// its own hash along. Three groups: <see cref="Browser"/> — the scripts of EUSignCP-JS and the bundled trust list in
/// <c>wwwroot/lib/eusign</c> (the client's bundle carries the scripts' hashes too and refuses to run another script) —
/// and the native modules of EUSignCP-CS per platform (<see cref="NativeGroup"/>), checked before the library is loaded.
/// A folder matches only with exactly the listed files: none missing, none changed and none added (a module the library
/// would load from its folder); the files the native library writes into its folder itself (<see cref="IsWrittenByLibrary"/>)
/// aside, and the compressed copies a publish writes beside the browser's files (<c>.br</c>, <c>.gz</c>), each of which
/// must unpack to its checked file.
/// </summary>
internal sealed class IitManifest
{
    /// <summary>
    /// The group of the browser library.
    /// </summary>
    public const string Browser = "browser";

    /// <summary>
    /// The name of the embedded manifest.
    /// </summary>
    private const string ResourceName = "ODC.Modules.Documents.IitManifest.json";

    /// <summary>
    /// The most a compressed copy of a file may unpack to: several times the largest file of the library.
    /// </summary>
    private const long MaxUnpacked = 256L << 20;

    /// <summary>
    /// The manifest built into the assembly.
    /// </summary>
    private static readonly Lazy<IitManifest> Embedded = new(Load);

    /// <summary>
    /// The groups: file paths (relative, with <c>/</c>) and their hashes (lower-case hexadecimal).
    /// </summary>
    private readonly FrozenDictionary<string, FrozenDictionary<string, string>> _groups;

    /// <summary>
    /// Initializes a new instance of the <see cref="IitManifest"/> class.
    /// </summary>
    /// <param name="groups">The groups.</param>
    public IitManifest(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> groups)
    {
        _groups = groups.ToFrozenDictionary(
            static g => g.Key,
            static g => g.Value.ToFrozenDictionary(static f => f.Key, static f => f.Value.ToLowerInvariant(), StringComparer.Ordinal),
            StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets the manifest of this version.
    /// </summary>
    public static IitManifest Shipped => Embedded.Value;

    /// <summary>
    /// Gets the group of the native modules of this platform (<c>windows-x64</c>, <c>linux-x64</c>), or null where the
    /// library has none.
    /// </summary>
    public static string? NativeGroup => RuntimeInformation.ProcessArchitecture != Architecture.X64
        ? null
        : OperatingSystem.IsWindows() ? "windows-x64" : OperatingSystem.IsLinux() ? "linux-x64" : null;

    /// <summary>
    /// Gets the names of the groups.
    /// </summary>
    public IEnumerable<string> Groups => _groups.Keys;

    /// <summary>
    /// Reads a manifest.
    /// </summary>
    /// <param name="json">The JSON: an object of groups, each an object of file paths and hashes.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="JsonException">The JSON is not such an object.</exception>
    public static IitManifest Parse(ReadOnlySpan<byte> json)
    {
        var groups = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(json)
            ?? throw new JsonException("The IIT manifest is empty.");
        return new IitManifest(groups.ToDictionary(static g => g.Key, static g => (IReadOnlyDictionary<string, string>)g.Value, StringComparer.Ordinal));
    }

    /// <summary>
    /// Whether a file of a group is one the native library writes into its own folder while it runs, so it is neither
    /// listed nor compared: the settings of its registry emulation (<c>*.ini</c>: <c>osplm.ini</c>, <c>ospus.ini</c>) —
    /// nothing the server relies on comes from them: every setting is made explicitly after <c>EUInitialize</c>
    /// (<see cref="IitSignatureVerifier"/>), and the settings file is one of its own — and its caches
    /// (<see cref="IsCache"/>), which the server removes before it loads the library.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <param name="file">The file's path in the group.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsWrittenByLibrary(string group, string file)
        => !string.Equals(group, Browser, StringComparison.Ordinal)
            && (file.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || IsCache(file));

    /// <summary>
    /// Whether a file is a cache of the native library: the tables of the ДСТУ 4145 curves it computes at its first
    /// national signature and writes next to its modules (<c>DSTU4145CacheN2.cap</c>, <c>DSTU4145CacheP2.cap</c>).
    /// </summary>
    /// <param name="file">The file's path or name.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsCache(string file) => file.EndsWith(".cap", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Removes the caches of the native library from its folder (and its subfolders), so the library reads no table the
    /// manifest did not check but only those it computes itself in this process. A cache that cannot be removed
    /// throws, and the library is not loaded.
    /// </summary>
    /// <param name="folder">The folder of the modules.</param>
    /// <returns>How many caches were removed.</returns>
    /// <exception cref="IOException">A cache cannot be removed.</exception>
    /// <exception cref="UnauthorizedAccessException">A cache may not be removed.</exception>
    public static int RemoveCaches(string folder)
    {
        // A pattern of three letters would also match longer extensions on Windows: the name decides.
        var caches = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(IsCache).ToList();
        foreach (var cache in caches)
        {
            File.Delete(cache);
        }

        return caches.Count;
    }

    /// <summary>
    /// The files of a group.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <returns>The paths and hashes (empty for an unknown group).</returns>
    public IReadOnlyDictionary<string, string> FilesOf(string group)
        => _groups.TryGetValue(group, out var files) ? files : FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Compares a folder (and its subfolders) with a group: every listed file present with its hash, nothing else.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <param name="folder">The folder.</param>
    /// <returns>What differs (empty when the folder holds exactly the checked files).</returns>
    public IReadOnlyList<string> Compare(string group, string folder)
    {
        if (!_groups.TryGetValue(group, out var expected) || expected.Count == 0)
        {
            return [$"the manifest lists no files of {group}"];
        }

        if (!Directory.Exists(folder))
        {
            return [$"{folder} does not exist"];
        }

        var problems = new List<string>();
        var present = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(folder, f).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(f => !IsWrittenByLibrary(group, f))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var (file, hash) in expected.OrderBy(static f => f.Key, StringComparer.Ordinal))
        {
            if (!present.Remove(file))
            {
                problems.Add($"{file} is missing");
            }
            else if (!string.Equals(HashOf(Path.Combine(folder, file)), hash, StringComparison.Ordinal))
            {
                problems.Add($"{file} differs from the checked release");
            }
        }

        // Publishing writes a compressed copy beside every static file, which the host serves to a browser that takes it
        // (MapStaticAssets): one is the checked file only when it unpacks to it.
        foreach (var copy in present.Order(StringComparer.Ordinal).ToList())
        {
            if (group != Browser || OriginalOf(copy) is not { } original || !expected.TryGetValue(original, out var hash))
            {
                continue;
            }

            present.Remove(copy);
            if (!string.Equals(UnpackedHashOf(Path.Combine(folder, copy)), hash, StringComparison.Ordinal))
            {
                problems.Add($"{copy} differs from the checked release");
            }
        }

        problems.AddRange(present.Order(StringComparer.Ordinal).Select(static f => $"{f} is not part of the checked release"));
        return problems;
    }

    /// <summary>
    /// The file a compressed copy stands for: its name without <c>.br</c> or <c>.gz</c>.
    /// </summary>
    /// <param name="file">The file's path.</param>
    /// <returns>The path of the original, or null when the file is no compressed copy.</returns>
    private static string? OriginalOf(string file)
        => file.EndsWith(".br", StringComparison.Ordinal) || file.EndsWith(".gz", StringComparison.Ordinal) ? file[..^3] : null;

    /// <summary>
    /// The SHA-256 of what a compressed copy unpacks to.
    /// </summary>
    /// <param name="path">The compressed file.</param>
    /// <returns>The hash (lower-case hexadecimal), or null when it does not unpack or unpacks to more than <see cref="MaxUnpacked"/>.</returns>
    private static string? UnpackedHashOf(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
            using Stream unpacked = path.EndsWith(".br", StringComparison.Ordinal)
                ? new BrotliStream(file, CompressionMode.Decompress)
                : new GZipStream(file, CompressionMode.Decompress);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 16];
            long total = 0;
            int read;
            while ((read = unpacked.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > MaxUnpacked)
                {
                    return null;
                }

                hash.AppendData(buffer, 0, read);
            }

            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// The SHA-256 of a file (lower-case hexadecimal).
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The hash.</returns>
    private static string HashOf(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>
    /// Reads the manifest built into the assembly.
    /// </summary>
    /// <returns>The manifest.</returns>
    private static IitManifest Load()
    {
        using var stream = typeof(IitManifest).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The IIT manifest {ResourceName} is not built into the assembly.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return Parse(memory.ToArray());
    }
}
