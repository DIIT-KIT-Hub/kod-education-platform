using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// A released migration is what its two files say, checked on the compiled assembly rather than on the text (review
/// R7-Y02): the CI gate (<c>.github/migrations/migration-list-gate.mjs</c>) pins the bytes of <c>&lt;id&gt;.cs</c> and
/// <c>&lt;id&gt;.Designer.cs</c> and <see cref="MigrationSourceTests"/> looks for a migrations namespace in the sources,
/// but a third part of a migration's partial class — overriding <c>UpOperations</c>, <c>Up</c>, <c>Down</c> or
/// <c>BuildTargetModel</c> — could hide in the model snapshot's file or outside the folder under a namespace the text
/// search does not read (<c>namespace @ODC.Web.Migrations…</c>). ODC.Web's portable PDB names the file of every
/// sequence point: every method of a migration type (its nested and compiler-generated types and property accessors
/// included, and the files of a part without methods) must come from that migration's two files in its database's
/// folder, every method of a model snapshot from the snapshot's file, and no other type of a server assembly may
/// derive from <see cref="Migration"/> or <see cref="ModelSnapshot"/> or carry <see cref="MigrationAttribute"/> or
/// <see cref="DbContextAttribute"/> beyond the migrations of <c>MigrationList.txt</c> and the two snapshots.
/// The documents of the PDB are the files of this disk too (review R7-Z01): each is a source of ODC.Web with the
/// content the compiler read (the SHA-256 it records) or a generated one, and every source is among them. A method a
/// <c>#line</c> directive attributes to another real file cannot be told from that file's own here — the compiler
/// records the directive's word and the real file's hash —, so <see cref="CompiledSourceTests"/> and the CI gate refuse
/// such directives in the sources.
/// </summary>
public sealed class MigrationAssemblyTests
{
    /// <summary>
    /// The kind of the custom debug information that lists the documents of a type with no method in them (Roslyn's
    /// <c>TypeDefinitionDocuments</c>: a partial part holding only fields, attributes or interfaces).
    /// </summary>
    private static readonly Guid TypeDefinitionDocuments = new("932E74BC-DBA9-4478-8D46-0F32A7BAB3D3");

    /// <summary>
    /// The algorithm of a document's hash the compiler uses (the portable PDB format's SHA-256).
    /// </summary>
    private static readonly Guid Sha256 = new("8829D00F-11B8-4213-878B-770E8597AC16");

    /// <summary>
    /// The databases (the contexts the list names, <c>Master|…</c>), each with a folder of its migrations.
    /// </summary>
    private static readonly string[] Databases = ["Master", "Organization"];

    /// <summary>
    /// What a type of the migrations is to EF Core.
    /// </summary>
    private enum Role
    {
        /// <summary>A migration (derives from <see cref="Migration"/> or carries <see cref="MigrationAttribute"/>).</summary>
        Migration,

        /// <summary>A model snapshot (derives from <see cref="ModelSnapshot"/>).</summary>
        Snapshot,

        /// <summary>Neither, yet bound to a context by <see cref="DbContextAttribute"/>.</summary>
        Bound,
    }

    [Fact]
    public void Every_method_of_a_migration_and_a_snapshot_comes_from_its_own_files()
    {
        var types = Compiled(ServerAssemblies.Host);
        var elsewhere = ServerAssemblies.All
            .Where(static a => a != ServerAssemblies.Host)
            .SelectMany(static a => a.GetTypes())
            .Where(static t => RoleOf(t) is not null)
            .Select(static t => $"{t.Assembly.GetName().Name}: {t.FullName}")
            .ToList();
        var problems = Problems(types, ListEntries());

        Assert.Equal(2, types.Count(static t => t.Role == Role.Snapshot));
        Assert.True(problems.Count == 0, "Code of the migrations comes from elsewhere than their own files, or a type the list does not name is one: " + string.Join("; ", problems));
        Assert.True(elsewhere.Count == 0, "Types of other assemblies than ODC.Web are migrations or snapshots: " + string.Join("; ", elsewhere));
    }

    [Fact]
    public void The_check_refuses_code_from_any_other_file_and_every_type_the_list_does_not_name()
    {
        const string Folder = "src/ODC.Web/Migrations/";
        string[] entries = ["Master|20261212224334_InitialCreate", "Organization|20261212224338_InitialCreate"];
        CompiledType MigrationOf(string context, string id, params string[] documents)
            => new($"_{id}", Role.Migration, id, context, true, documents.Length > 0 ? documents : [$"{Folder}{context}/{id}.cs", $"{Folder}{context}/{id}.Designer.cs"]);
        CompiledType SnapshotOf(string context, params string[] documents)
            => new($"{context}DbContextModelSnapshot", Role.Snapshot, null, context, true, documents.Length > 0 ? documents : [$"{Folder}{context}/{context}DbContextModelSnapshot.cs"]);
        CompiledType[] exact = [MigrationOf("Master", "20261212224334_InitialCreate"), MigrationOf("Organization", "20261212224338_InitialCreate"), SnapshotOf("Master"), SnapshotOf("Organization")];

        Assert.Empty(Problems(exact, entries));

        // A third part of the partial class: in the snapshot's file, outside the folder (namespace @ODC.Web.Migrations…),
        // in the other database's folder.
        foreach (var third in new[] { $"{Folder}Master/MasterDbContextModelSnapshot.cs", "src/ODC.Web/Hosting/Hidden.cs", "/elsewhere/Hidden.cs", $"{Folder}Organization/20261212224334_InitialCreate.cs" })
        {
            var hidden = MigrationOf("Master", "20261212224334_InitialCreate", $"{Folder}Master/20261212224334_InitialCreate.cs", $"{Folder}Master/20261212224334_InitialCreate.Designer.cs", third);
            var problem = Assert.Single(Problems([hidden, .. exact.Skip(1)], entries));
            Assert.Contains(third, problem, StringComparison.Ordinal);
        }

        // A snapshot with code of a migration's file, or of anything else.
        Assert.Contains($"{Folder}Master/20261212224334_InitialCreate.cs", Assert.Single(Problems([.. exact.Take(2), SnapshotOf("Master", $"{Folder}Master/MasterDbContextModelSnapshot.cs", $"{Folder}Master/20261212224334_InitialCreate.cs"), exact[3]], entries)), StringComparison.Ordinal);

        // Types the list does not name: a migration of its own, a base class between Migration and a migration, a second
        // snapshot, a type bound to a context that is neither, a migration missing from the assembly, an unknown context.
        Assert.Contains("not in MigrationList.txt", Assert.Single(Problems([.. exact, MigrationOf("Master", "20261214000000_Hidden")], entries)), StringComparison.Ordinal);
        Assert.Contains("does not derive from Migration itself", Assert.Single(Problems([exact[0] with { DirectBase = false }, .. exact.Skip(1)], entries)), StringComparison.Ordinal);
        Assert.Contains("no [Migration]", Assert.Single(Problems([.. exact, new CompiledType("HelperBase", Role.Migration, null, null, true, [$"{Folder}Master/20261212224334_InitialCreate.cs"])], entries)), StringComparison.Ordinal);
        Assert.Contains("second snapshot", Assert.Single(Problems([.. exact, SnapshotOf("Master") with { Name = "Other" }], entries)), StringComparison.Ordinal);
        Assert.Contains("neither a migration nor a snapshot", Assert.Single(Problems([.. exact, new CompiledType("Bound", Role.Bound, null, "Master", false, [])], entries)), StringComparison.Ordinal);
        Assert.Contains("is not in the assembly", Assert.Single(Problems(exact.Skip(1), entries)), StringComparison.Ordinal);
        Assert.Contains(Problems([.. exact.Take(3), SnapshotOf("Organization") with { Context = "Logs" }], entries), static p => p.Contains("Logs, no database of the cabinet", StringComparison.Ordinal));
        Assert.Contains("no snapshot", Assert.Single(Problems(exact.Take(3), entries)), StringComparison.Ordinal);
    }

    [Fact]
    public void The_assembly_is_built_from_the_sources_of_this_disk()
    {
        var root = ServerAssemblies.RepositoryRoot();
        var sources = ServerAssemblies.SourceFiles(Path.Combine(root, "src", "ODC.Web"))
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace(Path.DirectorySeparatorChar, '/'), static f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))), StringComparer.Ordinal);

        var problems = DocumentProblems(Documents(ServerAssemblies.Host), sources);

        Assert.True(problems.Count == 0, "ODC.Web was not built from the sources of this disk (build the tests again if they changed since): " + string.Join("; ", problems));
    }

    [Fact]
    public void The_check_refuses_a_document_that_is_no_source_one_of_other_content_and_a_source_left_out()
    {
        const string Program = "src/ODC.Web/Program.cs";
        const string Migration = "src/ODC.Web/Migrations/Master/20261212224334_InitialCreate.cs";
        var sources = new Dictionary<string, string>(StringComparer.Ordinal) { [Program] = "AA", [Migration] = "BB" };
        CompiledDocument[] exact = [new(Program, "AA"), new(Migration, "BB")];

        Assert.Empty(DocumentProblems(exact, sources));
        Assert.Empty(DocumentProblems([.. exact, new("src/ODC.Web/obj/Release/net11.0/ODC.Web.AssemblyInfo.cs", "CC"), new("src/ODC.Web/Microsoft.Gen.Logging/LoggerMessage.g.cs", "DD")], sources));

        // Another content than the file's, or none (a document only a #line directive names), a file that is no source of
        // the project (mapped, or compiled from elsewhere), and a source the compiler never read.
        Assert.Contains("other content", Assert.Single(DocumentProblems([exact[0], new(Migration, "EE")], sources)), StringComparison.Ordinal);
        Assert.Contains("other content", Assert.Single(DocumentProblems([exact[0], new(Migration, null)], sources)), StringComparison.Ordinal);
        Assert.Contains("no source", Assert.Single(DocumentProblems([.. exact, new("src/ODC.Web/Hidden.cs", "CC")], sources)), StringComparison.Ordinal);
        Assert.Contains("no source", Assert.Single(DocumentProblems([.. exact, new("/elsewhere/notes.txt", "CC")], sources)), StringComparison.Ordinal);
        Assert.Contains("was not compiled", Assert.Single(DocumentProblems([exact[0]], sources)), StringComparison.Ordinal);
    }

    /// <summary>
    /// What differs between the documents an assembly names and the sources of its project.
    /// </summary>
    /// <param name="documents">The documents of its PDB.</param>
    /// <param name="sources">The sources: their path in the repository and the SHA-256 of their content.</param>
    /// <returns>A description of each problem.</returns>
    private static List<string> DocumentProblems(IEnumerable<CompiledDocument> documents, IReadOnlyDictionary<string, string> sources)
    {
        var problems = new List<string>();
        var compiled = new HashSet<string>(StringComparer.Ordinal);
        foreach (var document in documents)
        {
            compiled.Add(document.Path);
            if (sources.TryGetValue(document.Path, out var hash))
            {
                if (document.Hash != hash)
                {
                    problems.Add($"{document.Path} was compiled with other content");
                }
            }
            else if (!IsGenerated(document.Path))
            {
                problems.Add($"{document.Path} is no source of ODC.Web");
            }
        }

        problems.AddRange(sources.Keys.Where(s => !compiled.Contains(s)).Select(static s => $"{s} was not compiled"));
        return problems;
    }

    /// <summary>
    /// Tells a file the build or a source generator writes (it lies in no folder of the sources).
    /// </summary>
    /// <param name="path">The document's path.</param>
    /// <returns><see langword="true"/> for a generated one.</returns>
    private static bool IsGenerated(string path)
        => path.StartsWith("src/ODC.Web/obj/", StringComparison.Ordinal)
            || path.EndsWith(".g.cs", StringComparison.Ordinal)
            || path.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What is wrong with the compiled migrations against the list.
    /// </summary>
    /// <param name="types">The types of the assembly that are migrations, snapshots or bound to a context.</param>
    /// <param name="entries">The entries of the list (<c>&lt;context&gt;|&lt;id&gt;</c>).</param>
    /// <returns>A description of each problem.</returns>
    private static List<string> Problems(IEnumerable<CompiledType> types, IEnumerable<string> entries)
    {
        const string Folder = "src/ODC.Web/Migrations/";
        var problems = new List<string>();
        var listed = entries.ToHashSet(StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        var snapshots = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in types)
        {
            string[] allowed;
            if (type.Context is { } known && !Databases.Contains(known))
            {
                problems.Add($"{type.Name} is bound to {known}, no database of the cabinet");
                continue;
            }

            switch (type.Role)
            {
                case Role.Migration when type.Id is null || type.Context is null:
                    problems.Add($"{type.Name} is a migration with no [Migration] or [DbContext]: a base class or a migration of its own");
                    continue;
                case Role.Migration:
                    var entry = $"{type.Context}|{type.Id}";
                    if (!listed.Contains(entry))
                    {
                        problems.Add($"{type.Name} ({entry}) is not in MigrationList.txt");
                        continue;
                    }

                    if (!found.Add(entry))
                    {
                        problems.Add($"{type.Name}: {entry} is a second migration of that id");
                    }

                    if (!type.DirectBase)
                    {
                        problems.Add($"{type.Name} does not derive from Migration itself");
                    }

                    allowed = [$"{Folder}{type.Context}/{type.Id}.cs", $"{Folder}{type.Context}/{type.Id}.Designer.cs"];
                    break;
                case Role.Snapshot when type.Context is null:
                    problems.Add($"{type.Name} is a snapshot with no [DbContext]");
                    continue;
                case Role.Snapshot:
                    if (!snapshots.Add(type.Context))
                    {
                        problems.Add($"{type.Name} is a second snapshot of {type.Context}");
                        continue;
                    }

                    if (!type.DirectBase)
                    {
                        problems.Add($"{type.Name} does not derive from ModelSnapshot itself");
                    }

                    allowed = [$"{Folder}{type.Context}/{type.Context}DbContextModelSnapshot.cs"];
                    break;
                default:
                    problems.Add($"{type.Name} carries [DbContext] but is neither a migration nor a snapshot");
                    continue;
            }

            problems.AddRange(type.Documents.Where(d => !allowed.Contains(d, StringComparer.Ordinal)).Select(d => $"{type.Name} has code from {d}"));
        }

        problems.AddRange(listed.Where(e => !found.Contains(e)).Select(static e => $"{e} of the list is not in the assembly"));
        problems.AddRange(Databases.Where(d => !snapshots.Contains(d)).Select(static d => $"{d} has no snapshot"));
        return problems;
    }

    /// <summary>
    /// The migrations, snapshots and types bound to a context of an assembly, each with the files its code comes from
    /// (read from the assembly's portable PDB, embedded or next to it).
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The types.</returns>
    private static List<CompiledType> Compiled(Assembly assembly)
    {
        using var pe = new PEReader(File.OpenRead(assembly.Location));
        using (var provider = OpenPdb(pe, assembly.Location))
        {
            var pdb = provider.GetMetadataReader();
            var metadata = pe.GetMetadataReader();
            var names = Names(pdb);
            string Relative(DocumentHandle handle) => names[handle];

            var types = new List<CompiledType>();
            foreach (var type in assembly.GetTypes())
            {
                if (RoleOf(type) is not { } role)
                {
                    continue;
                }

                var documents = new SortedSet<string>(StringComparer.Ordinal);
                Visit((TypeDefinitionHandle)MetadataTokens.EntityHandle(type.MetadataToken));
                var context = type.GetCustomAttribute<DbContextAttribute>()?.ContextType.Name;
                var database = context is not null && context.EndsWith("DbContext", StringComparison.Ordinal) ? context[..^"DbContext".Length] : context;
                var directBase = role == Role.Snapshot ? type.BaseType == typeof(ModelSnapshot) : type.BaseType == typeof(Migration);
                types.Add(new CompiledType(type.FullName ?? type.Name, role, type.GetCustomAttribute<MigrationAttribute>()?.Id, database, directBase, documents));

                // The files of every method with sequence points (accessors, constructors with field initializers of
                // any part, lambdas and iterators in nested types) and of the parts without methods.
                void Visit(TypeDefinitionHandle handle)
                {
                    var definition = metadata.GetTypeDefinition(handle);
                    foreach (var method in definition.GetMethods())
                    {
                        var information = pdb.GetMethodDebugInformation(method);
                        if (!information.SequencePointsBlob.IsNil)
                        {
                            documents.UnionWith(information.GetSequencePoints().Select(p => Relative(p.Document)));
                        }
                    }

                    foreach (var custom in pdb.GetCustomDebugInformation(handle).Select(h => pdb.GetCustomDebugInformation(h)))
                    {
                        if (pdb.GetGuid(custom.Kind) == TypeDefinitionDocuments)
                        {
                            var blob = pdb.GetBlobReader(custom.Value);
                            while (blob.RemainingBytes > 0)
                            {
                                documents.Add(Relative(MetadataTokens.DocumentHandle(blob.ReadCompressedInteger())));
                            }
                        }
                    }

                    foreach (var nested in definition.GetNestedTypes())
                    {
                        Visit(nested);
                    }
                }
            }

            return types;
        }
    }

    /// <summary>
    /// The documents an assembly's portable PDB names, each with the SHA-256 the compiler recorded.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The documents.</returns>
    private static List<CompiledDocument> Documents(Assembly assembly)
    {
        using var pe = new PEReader(File.OpenRead(assembly.Location));
        using var provider = OpenPdb(pe, assembly.Location);
        var pdb = provider.GetMetadataReader();
        var documents = new List<CompiledDocument>();
        foreach (var (handle, name) in Names(pdb))
        {
            var document = pdb.GetDocument(handle);
            var hashed = !document.Hash.IsNil && !document.HashAlgorithm.IsNil && pdb.GetGuid(document.HashAlgorithm) == Sha256;
            documents.Add(new CompiledDocument(name, hashed ? Convert.ToHexString(pdb.GetBlobBytes(document.Hash)) : null));
        }

        return documents;
    }

    /// <summary>
    /// Opens the portable PDB of an assembly, embedded or next to it.
    /// </summary>
    /// <param name="pe">The assembly's file.</param>
    /// <param name="location">Its path.</param>
    /// <returns>The PDB; the caller disposes it.</returns>
    private static MetadataReaderProvider OpenPdb(PEReader pe, string location)
        => pe.TryOpenAssociatedPortablePdb(location, static path => File.Exists(path) ? File.OpenRead(path) : null, out var found, out _) && found is not null
            ? found
            : throw new InvalidOperationException($"No portable PDB of {location}: the check reads where the code of the migrations comes from (DebugType portable, Directory.Build.props).");

    /// <summary>
    /// The documents' paths relative to the repository as the build wrote it (a deterministic build maps it to "/_/").
    /// </summary>
    /// <param name="pdb">The PDB.</param>
    /// <returns>The paths.</returns>
    private static Dictionary<DocumentHandle, string> Names(MetadataReader pdb)
    {
        const string Anchor = "src/ODC.Web/Program.cs";
        var names = pdb.Documents.ToDictionary(static h => h, h => pdb.GetString(pdb.GetDocument(h).Name).Replace('\\', '/'));
        var program = names.Values.SingleOrDefault(static n => n.EndsWith("/" + Anchor, StringComparison.Ordinal) || n == Anchor)
            ?? throw new InvalidOperationException("The PDB of ODC.Web names no Program.cs.");
        var prefix = program[..^Anchor.Length];
        return names.ToDictionary(static n => n.Key, n => n.Value.StartsWith(prefix, StringComparison.Ordinal) ? n.Value[prefix.Length..] : n.Value);
    }

    /// <summary>
    /// Tells what a type is to EF Core's migrations.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>Its role, or <see langword="null"/> when it is none of them.</returns>
    private static Role? RoleOf(Type type)
    {
        if (typeof(Migration).IsAssignableFrom(type) || type.IsDefined(typeof(MigrationAttribute), inherit: false))
        {
            return Role.Migration;
        }

        if (typeof(ModelSnapshot).IsAssignableFrom(type))
        {
            return Role.Snapshot;
        }

        return type.IsDefined(typeof(DbContextAttribute), inherit: false) ? Role.Bound : null;
    }

    /// <summary>
    /// The entries of <c>MigrationList.txt</c>.
    /// </summary>
    /// <returns>The entries (<c>&lt;context&gt;|&lt;id&gt;</c>).</returns>
    private static List<string> ListEntries()
        => File.ReadAllLines(Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "ODC.UnitTests", "Architecture", "MigrationList.txt"))
            .Select(static l => l.Trim())
            .Where(static l => l.Length > 0 && !l.StartsWith('#'))
            .ToList();

    /// <summary>
    /// A type of the migrations as compiled.
    /// </summary>
    /// <param name="Name">The type's full name.</param>
    /// <param name="Role">What it is to EF Core.</param>
    /// <param name="Id">The migration's identifier (<see cref="MigrationAttribute"/>), or <see langword="null"/>.</param>
    /// <param name="Context">The database of its <see cref="DbContextAttribute"/> (<c>Master</c>,
    /// <c>Organization</c>), or <see langword="null"/>.</param>
    /// <param name="DirectBase">Whether it derives from <see cref="Migration"/> or <see cref="ModelSnapshot"/> itself.</param>
    /// <param name="Documents">The files its code comes from, relative to the repository.</param>
    private sealed record CompiledType(string Name, Role Role, string? Id, string? Context, bool DirectBase, IReadOnlyCollection<string> Documents);

    /// <summary>
    /// A document the PDB names.
    /// </summary>
    /// <param name="Path">Its path, relative to the repository.</param>
    /// <param name="Hash">The SHA-256 of what the compiler read (upper-case hexadecimal), or <see langword="null"/>.</param>
    private sealed record CompiledDocument(string Path, string? Hash);
}
