using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ODC.Web.Infrastructure.Persistence;
using ODC.Web.Modules;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// Who reads which table: a module reads its own sets of the database contexts and the platform's (accounts, members,
/// structure, catalogs, the registry, audit, images) and asks another module through its contracts; the platform reads
/// none of a module's sets. A set belongs to the module of its entity's namespace (<c>ODC.Web.Modules.&lt;Name&gt;</c>),
/// else to the platform. Checked on the sources: every name a file gives a database context (a parameter, a field or a
/// variable of type <see cref="MasterDbContext"/> or <see cref="OrganizationDbContext"/>) followed by a set.
/// </summary>
public sealed partial class DataOwnershipTests
{
    /// <summary>
    /// The sets a module still reads of another module, with the reason. Every entry is a debt of the modular monolith
    /// plan: the list only shrinks, and an entry the code no longer needs fails <see cref="Every_listed_read_is_still_needed"/>.
    /// </summary>
    private static readonly Dictionary<(string Module, string Set), string> ForeignReads = new()
    {
    };

    /// <summary>
    /// The sets of a module the platform still reads, by the file that reads them, with the reason (stage 4 of the plan:
    /// the platform stops knowing the modules).
    /// </summary>
    private static readonly Dictionary<(string File, string Set), string> PlatformReads = new()
    {
    };

    /// <summary>
    /// The sets of both contexts and the owner of each (a module, or <c>Platform</c>).
    /// </summary>
    private static readonly Dictionary<string, string> Owners = SetsOf(typeof(MasterDbContext))
        .Concat(SetsOf(typeof(OrganizationDbContext)))
        .GroupBy(static s => s.Name)
        .ToDictionary(static g => g.Key, static g => g.First().Owner, StringComparer.Ordinal);

    [Fact]
    public void Modules_read_only_their_own_sets_and_the_platforms()
    {
        var violations = Reads()
            .Where(static r => r.Module is { } module && Owners[r.Set] != module && Owners[r.Set] != "Platform" && !ForeignReads.ContainsKey((module, r.Set)))
            .Select(static r => $"{r.File} reads {r.Set} of {Owners[r.Set]}")
            .Distinct()
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void The_platform_reads_no_set_of_a_module()
    {
        var violations = Reads()
            .Where(static r => r.Module is null && Owners[r.Set] != "Platform" && !PlatformReads.ContainsKey((Path.GetFileNameWithoutExtension(r.File), r.Set)))
            .Select(static r => $"{r.File} reads {r.Set} of {Owners[r.Set]}")
            .Distinct()
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Every_listed_read_is_still_needed()
    {
        var reads = Reads().ToList();
        var modules = reads.Where(static r => r.Module is not null).Select(static r => (r.Module!, r.Set)).ToHashSet();
        var platform = reads.Where(static r => r.Module is null).Select(static r => (Path.GetFileNameWithoutExtension(r.File), r.Set)).ToHashSet();

        Assert.Empty(ForeignReads.Keys.Where(k => !modules.Contains(k)).Select(static k => $"{k.Module} → {k.Set}"));
        Assert.Empty(PlatformReads.Keys.Where(k => !platform.Contains(k)).Select(static k => $"{k.File} → {k.Set}"));
    }

    [Fact]
    public void Every_set_has_an_owner_and_the_scanner_finds_reads()
    {
        Assert.Equal("Documents", Owners["Documents"]);
        Assert.Equal("Communication", Owners["Tickets"]);
        Assert.Equal("Platform", Owners["Members"]);
        Assert.Contains(Reads(), static r => r.Module == "Documents" && r.Set == "Documents");
    }

    /// <summary>
    /// Lists the sets of a context type with their owners: the platform's properties of the context and the modules'
    /// extension properties (compiled to static <c>get_</c> methods taking the context).
    /// </summary>
    /// <param name="context">The context type.</param>
    /// <returns>The set names and owners.</returns>
    private static IEnumerable<(string Name, string Owner)> SetsOf(Type context)
        => context.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static p => IsSet(p.PropertyType))
            .Select(static p => (p.Name, OwnerOf(p.PropertyType.GetGenericArguments()[0])))
            .Concat(ModuleCatalog.Assemblies
                .SelectMany(static a => a.GetTypes())
                .Where(static t => t is { IsAbstract: true, IsSealed: true })
                .SelectMany(static t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(m => m.Name.StartsWith("get_", StringComparison.Ordinal) && m.GetParameters() is [var receiver] && receiver.ParameterType == context && IsSet(m.ReturnType))
                .Select(static m => (m.Name[4..], OwnerOf(m.ReturnType.GetGenericArguments()[0]))));

    /// <summary>
    /// Tells whether a type is a <see cref="DbSet{TEntity}"/>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> for a set.</returns>
    private static bool IsSet(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DbSet<>);

    /// <summary>
    /// Finds the owner of an entity: the module of its namespace, else the platform.
    /// </summary>
    /// <param name="entity">The entity type.</param>
    /// <returns>The module or <c>Platform</c>.</returns>
    private static string OwnerOf(Type entity)
        => (entity.Namespace ?? string.Empty).Split('.') is ["ODC", "Web", "Modules", var module, ..] ? module : "Platform";

    /// <summary>
    /// Finds every read of a set in the server's sources (without the migrations and the contexts themselves).
    /// </summary>
    /// <returns>The file (relative to the project), its module (<see langword="null"/> for the platform) and the set.</returns>
    private static IEnumerable<(string File, string? Module, string Set)> Reads()
    {
        var root = Path.Combine(RepositoryRoot(), "src", "ODC.Web");
        var sets = string.Join('|', Owners.Keys.Select(Regex.Escape));
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file);
            var parts = relative.Split(Path.DirectorySeparatorChar);
            if (parts[0] is "bin" or "obj" || parts.Contains("Migrations"))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            var names = ContextName().Matches(text).Select(static m => m.Groups["name"].Value)
                .Concat(ResolvedContext().Matches(text).Select(static m => m.Groups["name"].Value))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (names.Count == 0)
            {
                continue;
            }

            var module = parts is ["Modules", var name, _, ..] ? name : null;
            var access = new Regex($@"\b(?:{string.Join('|', names.Select(Regex.Escape))})\s*\.\s*(?<set>{sets})\b", RegexOptions.CultureInvariant);
            foreach (Match match in access.Matches(text))
            {
                yield return (relative, module, match.Groups["set"].Value);
            }
        }
    }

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
    /// A parameter, field or variable declared with a context type.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\b(?:MasterDbContext|OrganizationDbContext)\??\s+(?<name>[A-Za-z_]\w*)\b")]
    private static partial Regex ContextName();

    /// <summary>
    /// A variable assigned a context resolved from a service provider.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\b(?:var\s+)?(?<name>[A-Za-z_]\w*)\s*=\s*[^;=\n]*?GetRequiredService<(?:MasterDbContext|OrganizationDbContext)>")]
    private static partial Regex ResolvedContext();
}
