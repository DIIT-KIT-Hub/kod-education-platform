using System.Collections.Frozen;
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
/// would load from its folder); the native library's own settings files (<see cref="IsSettingsFile"/>) aside.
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
    /// Whether a file of a group is a settings file of the native library (<c>*.ini</c> of its registry emulation): the
    /// library writes them into its own folder while it runs (<c>osplm.ini</c>, <c>ospus.ini</c>), so they are neither
    /// listed nor compared. Nothing the server relies on comes from them: every setting is made explicitly after
    /// <c>EUInitialize</c> (<see cref="IitSignatureVerifier"/>), and the settings file is one of its own.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <param name="file">The file's path in the group.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsSettingsFile(string group, string file)
        => !string.Equals(group, Browser, StringComparison.Ordinal) && file.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);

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
            .Where(f => !IsSettingsFile(group, f))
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

        problems.AddRange(present.Order(StringComparer.Ordinal).Select(static f => $"{f} is not part of the checked release"));
        return problems;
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
