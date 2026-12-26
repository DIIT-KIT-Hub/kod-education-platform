using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The manifest of the IIT library (review R3-N06/I12): <c>src/ODC.Web/Native/iit/manifest.json</c> lists the SHA-256 of
/// exactly the files the repository ships (the browser library with its bundled trust list and the native modules of
/// each platform), the assembly carries that very file, a folder matches only with exactly the listed files, and the
/// browser library is reported (log and readiness) when it is not the checked release. A new release of the library
/// rewrites the manifest: set <c>ODC_UPDATE_IIT_MANIFEST=1</c> and run this class.
/// </summary>
public sealed class IitManifestTests : IDisposable
{
    /// <summary>
    /// How the repository writes the manifest: two spaces of indent.
    /// </summary>
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, IndentSize = 2 };

    /// <summary>
    /// A folder for copies.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <inheritdoc />
    public void Dispose() => _folder.Dispose();

    [Fact]
    public void The_manifest_lists_exactly_the_files_the_repository_ships()
    {
        var web = Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "ODC.Web");
        var file = Path.Combine(web, "Native", "iit", "manifest.json");
        var groups = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            [IitManifest.Browser] = Path.Combine(web, "wwwroot", "lib", "eusign"),
            ["linux-x64"] = Path.Combine(web, "Native", "iit", "linux-x64"),
            ["windows-x64"] = Path.Combine(web, "Native", "iit", "windows-x64"),
        };
        var current = Manifest(groups);
        if (Environment.GetEnvironmentVariable("ODC_UPDATE_IIT_MANIFEST") == "1")
        {
            File.WriteAllText(file, current, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        var manifest = IitManifest.Parse(File.ReadAllBytes(file));

        Assert.Equal(groups.Keys, manifest.Groups.Order(StringComparer.Ordinal));
        foreach (var (group, folder) in groups)
        {
            Assert.True(manifest.Compare(group, folder) is [], $"{group}: {string.Join("; ", manifest.Compare(group, folder))}. A new release of the IIT library: set ODC_UPDATE_IIT_MANIFEST=1 and run dotnet test tests/Modules/ODC.Modules.Documents.UnitTests -c <your configuration> --no-build -- --filter-class {typeof(IitManifestTests).FullName}");
        }

        Assert.Equal(current.ReplaceLineEndings("\n"), File.ReadAllText(file).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Every_script_given_to_browsers_has_a_recorded_source()
    {
        // Review R7-V06: provenance.json names the source of every script of the browser group (tools/IitProvenance
        // rebuilds them from there).
        var web = Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "ODC.Web");
        using var provenance = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(web, "Native", "iit", "provenance.json")));
        var sources = provenance.RootElement.GetProperty("sources").EnumerateArray().ToList();
        var recorded = sources
            .SelectMany(static s => s.GetProperty("sections").GetProperty("files").EnumerateArray().Select(static f => f.GetString()!))
            .ToList();
        var data = provenance.RootElement.GetProperty("data").GetProperty("files").EnumerateObject().Select(static p => p.Name);
        var manifest = IitManifest.Parse(File.ReadAllBytes(Path.Combine(web, "Native", "iit", "manifest.json")));

        Assert.Equal(manifest.FilesOf(IitManifest.Browser).Keys.Order(StringComparer.Ordinal), recorded.Concat(data).Order(StringComparer.Ordinal));
        Assert.All(sources, static s => Assert.Matches("^https://[^/]+/.+$", s.GetProperty("url").GetString()!));
        Assert.All(sources, static s => Assert.Matches("^[0-9a-f]{64}$", s.GetProperty("sha256").GetString()!));
    }

    [Fact]
    public void Every_group_of_native_modules_has_a_recorded_archive()
    {
        // Review R7-Z02: provenance.json names the vendor's archive each group of native modules comes from
        // (tools/IitProvenance compares every module with it), and the guide of the folder names the same archive.
        var native = Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "ODC.Web", "Native", "iit");
        using var provenance = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(native, "provenance.json")));
        var archives = provenance.RootElement.GetProperty("archives").EnumerateArray().ToList();
        var recorded = archives.SelectMany(static a => a.GetProperty("groups").EnumerateObject().Select(static g => g.Name));
        var guide = File.ReadAllText(Path.Combine(native, "README.md"));

        Assert.Equal(
            IitManifest.Shipped.Groups.Where(static g => g != IitManifest.Browser).Order(StringComparer.Ordinal),
            recorded.Order(StringComparer.Ordinal));
        Assert.All(archives, static a => Assert.Matches("^https://[^/]+/.+[.]zip$", a.GetProperty("url").GetString()!));
        Assert.All(archives, static a => Assert.Matches("^[0-9a-f]{64}$", a.GetProperty("sha256").GetString()!));
        Assert.All(archives, a => Assert.Contains(a.GetProperty("url").GetString()!, guide, StringComparison.Ordinal));
        Assert.All(archives, a => Assert.Contains(a.GetProperty("sha256").GetString()!, guide, StringComparison.Ordinal));
    }

    [Fact]
    public void The_assembly_carries_the_manifest_of_the_repository()
    {
        var file = IitManifest.Parse(File.ReadAllBytes(Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "ODC.Web", "Native", "iit", "manifest.json")));

        Assert.Equal(file.Groups.Order(StringComparer.Ordinal), IitManifest.Shipped.Groups.Order(StringComparer.Ordinal));
        foreach (var group in file.Groups)
        {
            Assert.Equal(file.FilesOf(group).OrderBy(static f => f.Key, StringComparer.Ordinal), IitManifest.Shipped.FilesOf(group).OrderBy(static f => f.Key, StringComparer.Ordinal));
        }

        // The worker's scripts and nothing for hardware keys yet: their use needs a license of its own.
        Assert.Equal(["euscp.ex.js", "euscpm.js", "euscpt.js"], IitManifest.Shipped.FilesOf(IitManifest.Browser).Keys.Where(static f => f.EndsWith(".js", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Contains("data/CACertificates.p7b", IitManifest.Shipped.FilesOf(IitManifest.Browser).Keys);
        Assert.Contains("EUSignCP.dll", IitManifest.Shipped.FilesOf("windows-x64").Keys);
        Assert.Contains("euscp.so", IitManifest.Shipped.FilesOf("linux-x64").Keys);
    }

    [Fact]
    public void No_driver_of_hardware_keys_is_shipped()
    {
        // IIT licenses the use of hardware keys (tokens, smart cards, the network crypto module) apart, so until
        // the cabinet has that license it ships none of their drivers: of the key media modules only the manager and the file system's stay.
        var native = IitManifest.Shipped.Groups.Where(static g => g != IitManifest.Browser).SelectMany(static g => IitManifest.Shipped.FilesOf(g).Keys).ToList();

        Assert.Equal(
            ["KM.FileSystem.dll", "KM.dll", "km.fs.so", "km.so"],
            native.Where(static f => f.StartsWith("km", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(native, static f => f.StartsWith("nc", StringComparison.OrdinalIgnoreCase) || f.StartsWith("ek", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("ISCP.dll", native);
        Assert.DoesNotContain("EPCP.dll", native);
    }

    [Fact]
    public void The_repository_ships_no_settings_of_the_native_library_but_an_empty_user_file()
    {
        // The server names a settings file of its own before the library starts and makes every setting itself (the
        // store, revocation by OCSP as Signing:CheckRevocation says), so no settings file ships with the modules — the
        // vendor's osplm.ini (CheckCRLs=0, a store in /data/certificates) included — but the empty ospus.ini that keeps
        // the library from creating one in a read-only folder (review R7-Q05).
        var native = Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "ODC.Web", "Native", "iit");
        var settings = Directory.EnumerateFiles(native, "*", SearchOption.AllDirectories)
            .Where(static f => f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(native, f).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal);

        Assert.Equal(["linux-x64/ospus.ini"], settings);
        Assert.Equal(0, new FileInfo(Path.Combine(native, "linux-x64", "ospus.ini")).Length);
    }

    [Fact]
    public void A_folder_matches_only_with_exactly_the_listed_files()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder.Path, "lib")).FullName;
        Directory.CreateDirectory(Path.Combine(folder, "data"));
        File.WriteAllText(Path.Combine(folder, "a.js"), "first()");
        File.WriteAllText(Path.Combine(folder, "data", "b.json"), "[]");
        var manifest = new IitManifest(new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["g"] = new Dictionary<string, string> { ["a.js"] = Hash("first()").ToUpperInvariant(), ["data/b.json"] = Hash("[]") },
        });

        Assert.Empty(manifest.Compare("g", folder));

        File.WriteAllText(Path.Combine(folder, "a.js"), "first();evil()");
        File.WriteAllText(Path.Combine(folder, "data", "c.js"), "evil()");
        File.Delete(Path.Combine(folder, "data", "b.json"));

        Assert.Equal(["a.js differs from the checked release", "data/b.json is missing", "data/c.js is not part of the checked release"], manifest.Compare("g", folder));
        Assert.Equal(["the manifest lists no files of other"], manifest.Compare("other", folder));
        Assert.Equal([$"{Path.Combine(folder, "none")} does not exist"], manifest.Compare("g", Path.Combine(folder, "none")));
    }

    [Fact]
    public void The_files_the_native_library_writes_are_its_own_but_count_in_the_browser_library()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder.Path, "iit")).FullName;
        File.WriteAllText(Path.Combine(folder, "euscp.so"), "module");
        File.WriteAllText(Path.Combine(folder, "osplm.ini"), "[\\SOFTWARE]");
        File.WriteAllText(Path.Combine(folder, "ospus.ini"), string.Empty);
        File.WriteAllText(Path.Combine(folder, "DSTU4145CacheN2.cap"), "tables");
        var files = new Dictionary<string, string> { ["euscp.so"] = Hash("module") };
        var manifest = new IitManifest(new Dictionary<string, IReadOnlyDictionary<string, string>> { ["linux-x64"] = files, [IitManifest.Browser] = files });

        Assert.Empty(manifest.Compare("linux-x64", folder));
        Assert.Equal(
            ["DSTU4145CacheN2.cap is not part of the checked release", "osplm.ini is not part of the checked release", "ospus.ini is not part of the checked release"],
            manifest.Compare(IitManifest.Browser, folder));
        Assert.True(IitManifest.IsWrittenByLibrary("windows-x64", "OSPLM.INI"));
        Assert.True(IitManifest.IsWrittenByLibrary("linux-x64", "DSTU4145CacheP2.CAP"));
        Assert.False(IitManifest.IsWrittenByLibrary("windows-x64", "EUSignCP.dll"));
        Assert.False(IitManifest.IsWrittenByLibrary("windows-x64", "tables.capture"));
        Assert.False(IitManifest.IsWrittenByLibrary(IitManifest.Browser, "a.ini"));

        // The caches go before the library is loaded, nothing else does.
        File.WriteAllText(Path.Combine(folder, "tables.capture"), "kept");
        Assert.Equal(1, IitManifest.RemoveCaches(folder));
        Assert.Equal(["euscp.so", "osplm.ini", "ospus.ini", "tables.capture"], Directory.EnumerateFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_compressed_copy_of_a_browser_file_counts_only_when_it_unpacks_to_the_checked_file()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder.Path, "published")).FullName;
        File.WriteAllText(Path.Combine(folder, "a.js"), "first()");
        var files = new Dictionary<string, string> { ["a.js"] = Hash("first()") };
        var manifest = new IitManifest(new Dictionary<string, IReadOnlyDictionary<string, string>> { [IitManifest.Browser] = files, ["linux-x64"] = files });
        Pack(Path.Combine(folder, "a.js.br"), "first()", static file => new BrotliStream(file, CompressionLevel.Fastest));
        Pack(Path.Combine(folder, "a.js.gz"), "first()", static file => new GZipStream(file, CompressionLevel.Fastest));

        // What a publish writes beside the static files it serves compressed.
        Assert.Empty(manifest.Compare(IitManifest.Browser, folder));

        // The native modules have no copies: whatever stands beside them is one file too many.
        Assert.Equal(["a.js.br is not part of the checked release", "a.js.gz is not part of the checked release"], manifest.Compare("linux-x64", folder));

        Pack(Path.Combine(folder, "a.js.br"), "first();evil()", static file => new BrotliStream(file, CompressionLevel.Fastest));
        File.WriteAllText(Path.Combine(folder, "a.js.gz"), "no archive");
        File.WriteAllText(Path.Combine(folder, "b.js.br"), "of no checked file");

        Assert.Equal(
            ["a.js.br differs from the checked release", "a.js.gz differs from the checked release", "b.js.br is not part of the checked release"],
            manifest.Compare(IitManifest.Browser, folder));
    }

    [Fact]
    public void The_browser_library_as_shipped_is_intact()
    {
        var (integrity, logger) = Integrity(CopyOfTheBrowserLibrary());

        var state = integrity.Check();

        Assert.True(state.Intact, string.Join("; ", state.Problems));
        Assert.Empty(state.Problems);
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public void A_changed_added_or_missing_file_of_the_browser_library_is_reported_and_logged()
    {
        var library = CopyOfTheBrowserLibrary();
        var (integrity, logger) = Integrity(library);
        Assert.True(integrity.Check().Intact);

        var script = Path.Combine(library, "euscpm.js");
        var bytes = File.ReadAllBytes(script);
        bytes[0] ^= 0x01;
        File.WriteAllBytes(script, bytes);
        File.SetLastWriteTimeUtc(script, DateTime.UtcNow.AddMinutes(1));
        File.WriteAllText(Path.Combine(library, "extra.js"), "evil()");
        File.Delete(Path.Combine(library, "data", "CAs.json"));

        var state = integrity.Check();

        Assert.False(state.Intact);
        Assert.Equal(["data/CAs.json is missing", "euscpm.js differs from the checked release", "extra.js is not part of the checked release"], state.Problems);
        var error = Assert.Single(logger.Messages);
        Assert.Contains("euscpm.js differs", error, StringComparison.Ordinal);
        Assert.Contains("browsers refuse to sign with it", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_changed_script_of_the_same_size_and_time_is_still_found_once_anything_else_changes()
    {
        var library = CopyOfTheBrowserLibrary();
        var (integrity, _) = Integrity(library);
        Assert.True(integrity.Check().Intact);

        // The answer is kept while every file keeps its size and time of writing; another file appearing is enough to
        // hash every file again.
        var script = Path.Combine(library, "euscpt.js");
        var written = File.GetLastWriteTimeUtc(script);
        var bytes = File.ReadAllBytes(script);
        bytes[^1] ^= 0x01;
        File.WriteAllBytes(script, bytes);
        File.SetLastWriteTimeUtc(script, written);
        File.WriteAllText(Path.Combine(library, "note.txt"), "x");

        Assert.Contains("euscpt.js differs from the checked release", integrity.Check().Problems);
    }

    [Fact]
    public void Without_the_library_the_check_fails()
    {
        var (integrity, _) = Integrity(Path.Combine(_folder.Path, "wwwroot", "lib", "eusign"));

        var state = integrity.Check();

        Assert.False(state.Intact);
        Assert.Contains("does not exist", Assert.Single(state.Problems), StringComparison.Ordinal);
    }

    /// <summary>
    /// The manifest of folders as the repository keeps it: groups and files in ordinal order, two spaces of indent.
    /// </summary>
    /// <param name="groups">The folders by group.</param>
    /// <returns>The JSON.</returns>
    private static string Manifest(SortedDictionary<string, string> groups)
    {
        var manifest = groups.ToDictionary(
            static g => g.Key,
            static g => new SortedDictionary<string, string>(
                Directory.EnumerateFiles(g.Value, "*", SearchOption.AllDirectories)
                    .Where(f => !IitManifest.IsWrittenByLibrary(g.Key, Path.GetRelativePath(g.Value, f).Replace(Path.DirectorySeparatorChar, '/')))
                    .ToDictionary(
                    f => Path.GetRelativePath(g.Value, f).Replace(Path.DirectorySeparatorChar, '/'),
                    static f => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(f)))),
                StringComparer.Ordinal));
        var ordered = new SortedDictionary<string, SortedDictionary<string, string>>(manifest, StringComparer.Ordinal);
        return JsonSerializer.Serialize(ordered, Indented) + "\n";
    }

    /// <summary>
    /// The SHA-256 of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The hash (lower case).</returns>
    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// Writes a compressed copy of a text.
    /// </summary>
    /// <param name="path">The file to write.</param>
    /// <param name="text">The text.</param>
    /// <param name="pack">Makes the compressing stream over the file.</param>
    private static void Pack(string path, string text, Func<Stream, Stream> pack)
    {
        using var file = File.Create(path);
        using var packed = pack(file);
        packed.Write(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>
    /// Copies the repository's browser library into the web root of the temporary folder.
    /// </summary>
    /// <returns>The copy's folder.</returns>
    private string CopyOfTheBrowserLibrary()
    {
        var source = Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "ODC.Web", "wwwroot", "lib", "eusign");
        var target = Path.Combine(_folder.Path, "wwwroot", "lib", "eusign");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        return target;
    }

    /// <summary>
    /// The check of the browser library over the temporary folder's web root.
    /// </summary>
    /// <param name="library">The library's folder (inside the web root).</param>
    /// <returns>The check and its log.</returns>
    private (SigningLibraryIntegrity Integrity, RecordingLogger<SigningLibraryIntegrity> Logger) Integrity(string library)
    {
        Assert.Equal(Path.Combine(_folder.Path, "wwwroot", "lib", "eusign"), library);
        var logger = new RecordingLogger<SigningLibraryIntegrity>();
        return (new SigningLibraryIntegrity(new WebEnvironment(_folder.Path), logger), logger);
    }
}
