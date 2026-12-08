using System.Reflection;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// The rules that keep an organization's data in its own database: an organization's database is opened only through the
/// organization of the unit of work (never built by hand), the organization of a unit of work is chosen only by the
/// request pipeline or the server's own scopes, the private folder is reached only through the storages, and only the
/// platform's infrastructure knows the databases' credentials. The compiler enforces them
/// (Microsoft.CodeAnalysis.BannedApiAnalyzers, <c>src/BannedSymbols.txt</c> and <c>src/BannedSymbols.Outside.txt</c>; a
/// place that may break one says why in a <c>#pragma warning disable RS0030</c>), so these tests only check that the
/// lists are in force: every project reads them and every entry still names a symbol that exists (an entry that names
/// nothing bans nothing).
/// </summary>
public sealed class TenancyArchitectureTests
{
    /// <summary>
    /// The lists in <c>src</c>, with the projects that must read each one.
    /// </summary>
    private static readonly (string File, string[] Readers)[] Lists =
    [
        ("BannedSymbols.txt", ["ODC.Server.props", Path.Combine("ODC.Web", "ODC.Web.csproj")]),
        ("BannedSymbols.Outside.txt", ["ODC.Server.props", Path.Combine("ODC.Web", "ODC.Web.csproj")]),
    ];

    [Fact]
    public void The_server_projects_read_the_lists_of_banned_symbols()
    {
        var src = Path.Combine(ServerAssemblies.RepositoryRoot(), "src");

        foreach (var (file, readers) in Lists)
        {
            Assert.True(File.Exists(Path.Combine(src, file)), file);
            foreach (var reader in readers)
            {
                Assert.Contains($"{file}\"", File.ReadAllText(Path.Combine(src, reader)), StringComparison.Ordinal);
            }
        }

        // The platform's own infrastructure is the one place that knows the connections and secrets, so only it skips the
        // second list; the modules take it through the shared props file.
        Assert.Contains("'$(MSBuildProjectName)' != 'ODC.Platform'", File.ReadAllText(Path.Combine(src, "ODC.Server.props")), StringComparison.Ordinal);
        foreach (var project in ServerAssemblies.SourceProjects().Where(static p => Path.GetFileName(p).StartsWith("ODC.Modules.", StringComparison.Ordinal) && !Path.GetFileName(p).EndsWith(".Contracts", StringComparison.Ordinal)))
        {
            Assert.Contains("ODC.Server.props", File.ReadAllText(Directory.EnumerateFiles(project, "*.csproj").Single()), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_banned_symbol_names_something_that_exists()
    {
        var src = Path.Combine(ServerAssemblies.RepositoryRoot(), "src");
        var assemblies = ServerAssemblies.All.Append(typeof(Npgsql.NpgsqlConnection).Assembly).ToList();
        var entries = Lists
            .SelectMany(list => File.ReadAllLines(Path.Combine(src, list.File)))
            .Where(static line => line.Length > 1 && line[1] == ':')
            .Select(static line => line.Split(';')[0])
            .ToList();

        Assert.NotEmpty(entries);
        var missing = entries.Where(entry => !Exists(entry, assemblies)).ToList();

        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    /// <summary>
    /// Tells whether the symbol of a documentation comment ID (<c>T:</c>, <c>M:</c> or <c>P:</c>) exists.
    /// </summary>
    /// <param name="id">The ID.</param>
    /// <param name="assemblies">The assemblies to look in.</param>
    /// <returns><see langword="true"/> when the type, and for a member its name, is found.</returns>
    private static bool Exists(string id, List<Assembly> assemblies)
    {
        var name = id[2..];
        if (id[0] == 'T')
        {
            return assemblies.Any(a => a.GetType(name) is not null);
        }

        var open = name.IndexOf('(', StringComparison.Ordinal);
        var path = (open < 0 ? name : name[..open]).Split('.');

        // A constructor is "#ctor": the member's name follows the type's full name.
        var member = path[^1];
        var type = string.Join('.', path[..^1]);
        if (member == "#ctor")
        {
            member = ".ctor";
        }

        return assemblies.Select(a => a.GetType(type)).OfType<Type>().Any(t => t.GetMember(member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).Length > 0);
    }
}
