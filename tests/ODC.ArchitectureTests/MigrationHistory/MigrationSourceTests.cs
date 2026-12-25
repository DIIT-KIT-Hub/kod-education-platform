using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.ArchitectureTests.MigrationHistory;

/// <summary>
/// A migration is a record of what a database looked like when it was made (review R4-Q07): it never reads the
/// application's code, whose constants and types change later — a migration that read
/// <see cref="AuditArchives.AppendOnlySql"/> would run today's SQL on a database made before, and a squash would bake
/// the newest one into the oldest migration. Only the namespaces of .NET, EF Core and Npgsql are used, and no type of
/// the cabinet appears in their code (the generated designer files and snapshots name the context in an attribute,
/// which is how EF Core finds them, and are left out).
/// </summary>
public sealed partial class MigrationSourceTests
{
    /// <summary>
    /// The namespaces a migration may import; <c>NpgsqlTypes</c> is Npgsql's own (the type of a <c>tsvector</c> column).
    /// </summary>
    private static readonly string[] AllowedNamespaces = ["System", "Microsoft.EntityFrameworkCore", "Npgsql", "NpgsqlTypes"];

    /// <summary>
    /// The databases (the contexts the list names, <c>Master|…</c>), each with a folder of its migrations.
    /// </summary>
    private static readonly string[] Databases = ["Master", "Organization"];

    [Fact]
    public void Migrations_use_only_dotnet_ef_core_and_npgsql_and_no_type_of_the_cabinet()
    {
        var cabinetTypes = CabinetTypeNames();
        var problems = new List<string>();
        foreach (var file in MigrationSources())
        {
            var name = Path.GetFileName(file);
            var code = CodeOf(File.ReadAllText(file));
            foreach (Match import in UsingPattern().Matches(code))
            {
                var imported = import.Groups["namespace"].Value;
                if (!AllowedNamespaces.Any(a => imported == a || imported.StartsWith(a + ".", StringComparison.Ordinal)))
                {
                    problems.Add($"{name}: using {imported}");
                }
            }

            var body = NamespacePattern().Replace(UsingPattern().Replace(code, string.Empty), string.Empty);
            if (body.Contains("ODC.", StringComparison.Ordinal))
            {
                problems.Add($"{name}: names a namespace of the cabinet");
            }

            foreach (var identifier in IdentifierPattern().Matches(body).Select(static m => m.Value).Distinct(StringComparer.Ordinal))
            {
                if (cabinetTypes.Contains(identifier))
                {
                    problems.Add($"{name}: {identifier}");
                }
            }
        }

        Assert.True(problems.Count == 0, "Migrations reference the application's code; write the values out instead: " + string.Join("; ", problems));
    }

    [Fact]
    public void The_check_finds_a_constant_of_the_cabinet_and_its_namespace()
    {
        var code = CodeOf(
            """
            using System;
            using Microsoft.EntityFrameworkCore.Migrations;
            using ODC.Platform.Infrastructure.Tenancy.Databases;

            namespace ODC.Web.Migrations.Master;

            /// <summary>Uses <see cref="Nothing"/>.</summary>
            public partial class _1_A : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    // AuditEntry in a comment is no reference.
                    migrationBuilder.Sql("AuditEntry in a string is none either");
                    migrationBuilder.Sql(AuditArchives.AppendOnlySql);
                }
            }
            """);

        Assert.Contains("ODC.Platform.Infrastructure.Tenancy.Databases", UsingPattern().Matches(code).Select(static m => m.Groups["namespace"].Value));
        var identifiers = IdentifierPattern().Matches(code).Select(static m => m.Value).ToList();
        Assert.Contains("AuditArchives", identifiers);
        Assert.DoesNotContain("AuditEntry", identifiers);
        Assert.Contains("AuditArchives", CabinetTypeNames());
        Assert.DoesNotContain("Migration", CabinetTypeNames());
    }

    [Fact]
    public void The_newest_migration_of_each_database_installs_the_trigger_of_the_application()
    {
        // AuditArchives.AppendOnlySql is the one text of the trigger: tests and new databases of the tests use it, and
        // the newest migration that writes the trigger must write exactly it (else a database would run another).
        var expected = Normalized(AuditArchives.AppendOnlySql);
        foreach (var folder in new[] { "Master", "Organization" })
        {
            var newest = MigrationSources()
                .Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == folder)
                .Where(static f => File.ReadAllText(f).Contains("FUNCTION audit_entries_append_only()", StringComparison.Ordinal))
                .OrderBy(static f => Path.GetFileName(f), StringComparer.Ordinal)
                .Last();
            var text = File.ReadAllText(newest);
            var up = text[text.IndexOf("void Up(", StringComparison.Ordinal)..text.IndexOf("void Down(", StringComparison.Ordinal)];

            Assert.True(Normalized(up).Contains(expected, StringComparison.Ordinal), $"{Path.GetFileName(newest)} does not write AuditArchives.AppendOnlySql: add a migration of both databases with its text.");
        }
    }

    [Fact]
    public void A_migration_is_its_two_files_and_nothing_else_declares_its_namespace()
    {
        // A third part of a migration's partial class, or a helper its code calls, would change a released migration
        // without changing the two files the CI gate pins (review R5-W01); a second "snapshot" or a migration the list
        // does not name would slip past a check of file names alone (review R5-X01): the migrations folder holds exactly
        // the two files of every migration of MigrationList.txt in its database's folder and the two model snapshots,
        // and no other source declares their namespaces.
        var root = RepositoryRoot();
        var folder = Path.Combine(root, "src", "ODC.Web", "Migrations");
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(folder, f).Replace(Path.DirectorySeparatorChar, '/'))
            .ToList();
        var entries = File.ReadAllLines(Path.Combine(root, "tests", "ODC.ArchitectureTests", "MigrationHistory", "MigrationList.txt"))
            .Select(static l => l.Trim())
            .Where(static l => l.Length > 0 && !l.StartsWith('#'));
        var problems = LayoutProblems(files, entries);
        var elsewhere = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .Where(static f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(static f => MigrationNamespacePattern().IsMatch(CodeOf(File.ReadAllText(f))))
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();

        Assert.True(problems.Count == 0, "The migrations folder does not hold exactly the migrations of MigrationList.txt: " + string.Join("; ", problems));
        Assert.True(elsewhere.Count == 0, "Sources outside the migrations folder declare a migrations namespace: " + string.Join(", ", elsewhere));
        Assert.Matches(MigrationNamespacePattern(), "namespace ODC.Web.Migrations.Master;");
    }

    [Fact]
    public void The_layout_check_refuses_every_file_the_list_does_not_name_and_every_file_it_names_that_is_missing()
    {
        string[] entries = ["Master|20261210140149_InitialCreate", "Organization|20261210140211_InitialCreate"];
        string[] exact =
        [
            "Master/20261210140149_InitialCreate.cs",
            "Master/20261210140149_InitialCreate.Designer.cs",
            "Master/MasterDbContextModelSnapshot.cs",
            "Organization/20261210140211_InitialCreate.cs",
            "Organization/20261210140211_InitialCreate.Designer.cs",
            "Organization/OrganizationDbContextModelSnapshot.cs",
        ];

        Assert.Empty(LayoutProblems(exact, entries));

        // Each loophole of a check by file name alone (reviews R5-W01, R5-X01).
        foreach (var extra in new[] { "Master/20261210140149_InitialCreate.Extra.cs", "Master/HelperModelSnapshot.cs", "Organization/20261210150000_Undeclared.cs", "Organization/20261210140149_InitialCreate.cs", "20261210140149_InitialCreate.Designer.cs", "Master/trigger.sql" })
        {
            Assert.Equal([$"{extra} belongs to no migration of the list"], LayoutProblems([.. exact, extra], entries));
        }

        Assert.Equal(["Organization/OrganizationDbContextModelSnapshot.cs is missing"], LayoutProblems(exact.Where(static f => !f.EndsWith("OrganizationDbContextModelSnapshot.cs", StringComparison.Ordinal)), entries));
        Assert.Equal(["Master/20261210140149_InitialCreate.Designer.cs is missing"], LayoutProblems(exact.Where(static f => !f.EndsWith("Designer.cs", StringComparison.Ordinal) || f.StartsWith("Organization/", StringComparison.Ordinal)), entries));
        Assert.Equal(["the list names Logs|20261210140149_InitialCreate, which is no migration of the cabinet's databases"], LayoutProblems(exact, [.. entries, "Logs|20261210140149_InitialCreate"]));
    }

    /// <summary>
    /// What is wrong with the migrations folder against the list (reviews R5-W01, R5-X01), like the CI gate
    /// (<c>.github/migrations/migration-list-gate.mjs</c>, <c>layoutProblems</c>): every file the list does not account
    /// for, every file it names that is missing, and every entry that names no database of the cabinet. The folder
    /// must hold exactly <c>&lt;Context&gt;/&lt;id&gt;.cs</c> and <c>&lt;Context&gt;/&lt;id&gt;.Designer.cs</c> of every
    /// entry and <c>&lt;Context&gt;/&lt;Context&gt;DbContextModelSnapshot.cs</c> of both databases.
    /// </summary>
    /// <param name="files">The files of the folder, relative to it with <c>/</c> between the parts.</param>
    /// <param name="entries">The entries of the list (<c>&lt;context&gt;|&lt;id&gt;</c>).</param>
    /// <returns>A description of each problem.</returns>
    private static List<string> LayoutProblems(IEnumerable<string> files, IEnumerable<string> entries)
    {
        var expected = new List<string>();
        var problems = new List<string>();
        foreach (var context in Databases)
        {
            expected.Add($"{context}/{context}DbContextModelSnapshot.cs");
        }

        foreach (var entry in entries)
        {
            var bar = entry.IndexOf('|', StringComparison.Ordinal);
            var context = bar < 0 ? string.Empty : entry[..bar];
            var id = entry[(bar + 1)..];
            if (!Databases.Contains(context) || !MigrationIdPattern().IsMatch(id))
            {
                problems.Add($"the list names {entry}, which is no migration of the cabinet's databases");
                continue;
            }

            expected.Add($"{context}/{id}.cs");
            expected.Add($"{context}/{id}.Designer.cs");
        }

        var present = files.ToList();
        problems.AddRange(present.Where(f => !expected.Contains(f, StringComparer.Ordinal)).Select(static f => $"{f} belongs to no migration of the list"));
        problems.AddRange(expected.Where(f => !present.Contains(f, StringComparer.Ordinal)).Select(static f => $"{f} is missing"));
        return problems;
    }

    /// <summary>
    /// The migrations' own sources (not the generated designer files and snapshots).
    /// </summary>
    /// <returns>The paths.</returns>
    private static List<string> MigrationSources()
    {
        var folder = Path.Combine(RepositoryRoot(), "src", "ODC.Web", "Migrations");
        var files = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(static f => !f.EndsWith(".Designer.cs", StringComparison.Ordinal) && !f.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal))
            .ToList();
        Assert.True(files.Count >= 2, "No migration sources were found.");
        return files;
    }

    /// <summary>
    /// The code of a source without its comments and string literals.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The code.</returns>
    private static string CodeOf(string source)
    {
        var code = RawStringPattern().Replace(source, "\"\"");
        code = StringPattern().Replace(code, "\"\"");
        return CommentPattern().Replace(code, string.Empty);
    }

    /// <summary>
    /// The names of the types of the cabinet (every server assembly, its migrations left out), less the names .NET, EF
    /// Core and Npgsql use as well (a name a migration may mean as theirs).
    /// </summary>
    /// <returns>The names.</returns>
    private static HashSet<string> CabinetTypeNames()
    {
        var theirs = new[] { typeof(object).Assembly, typeof(Migration).Assembly, typeof(MigrationBuilder).Assembly, typeof(NpgsqlValueGenerationStrategy).Assembly }
            .SelectMany(static a => a.GetExportedTypes())
            .Select(static t => BareName(t.Name))
            .ToHashSet(StringComparer.Ordinal);
        return ServerAssemblies.All
            .SelectMany(static a => a.GetTypes())
            .Where(static t => t.Namespace is { } ns && !ns.StartsWith("ODC.Web.Migrations", StringComparison.Ordinal) && !t.Name.StartsWith('<'))
            .Select(static t => BareName(t.Name))
            .Where(n => !theirs.Contains(n))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// A type's name without its generic arity.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The bare name.</returns>
    private static string BareName(string name) => name.IndexOf('`', StringComparison.Ordinal) is var tick and >= 0 ? name[..tick] : name;

    /// <summary>
    /// The text with every run of white space made one space.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The normalized text.</returns>
    private static string Normalized(string text) => WhiteSpace().Replace(text, " ").Trim();

    /// <summary>
    /// Finds the repository root (the folder with the solution file).
    /// </summary>
    /// <returns>The path.</returns>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OrganizationalDocumentsCabinet.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    /// <summary>
    /// A raw string literal.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("\"\"\"[\\s\\S]*?\"\"\"")]
    private static partial Regex RawStringPattern();

    /// <summary>
    /// A regular or verbatim string literal.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("@?\\$?\"(?:[^\"\\\\\\n]|\\\\.|\"\")*\"")]
    private static partial Regex StringPattern();

    /// <summary>
    /// A line comment (documentation comments too).
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("//.*$", RegexOptions.Multiline)]
    private static partial Regex CommentPattern();

    /// <summary>
    /// A using directive.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^\s*using\s+(?:static\s+)?(?<namespace>[\w.]+)\s*;", RegexOptions.Multiline)]
    private static partial Regex UsingPattern();

    /// <summary>
    /// The file-scoped or block namespace declaration.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^\s*namespace\s+[\w.]+\s*;?", RegexOptions.Multiline)]
    private static partial Regex NamespacePattern();

    /// <summary>
    /// An identifier that may name a type: one that begins with a capital letter and is not a member after a dot.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"(?<![\w.])[A-Z]\w*")]
    private static partial Regex IdentifierPattern();

    /// <summary>
    /// A migration's identifier as EF Core writes it (<c>20261210140149_InitialCreate</c>).
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^\d{14}_\w+$")]
    private static partial Regex MigrationIdPattern();

    /// <summary>
    /// A declaration of the migrations' namespace (or one under it).
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^\s*namespace\s+ODC\.Web\.Migrations\b", RegexOptions.Multiline)]
    private static partial Regex MigrationNamespacePattern();

    /// <summary>
    /// A run of white space.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
}
