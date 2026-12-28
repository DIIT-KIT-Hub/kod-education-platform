using System.Xml.Linq;

namespace ODC.ArchitectureTests.Operations;

/// <summary>
/// The packages come from nuget.org alone, whatever sources the machine of a build has configured (audit OPS-06:
/// dependency confusion), and the commands that choose a version (<c>dotnet package add</c>, <c>dotnet package
/// update</c>) choose none younger than three days. Only they wait: a version written by hand, and a restore, which
/// takes what the lock file names, are not held back by that setting (review R7-C07).
/// </summary>
public sealed class NuGetConfigTests
{
    [Fact]
    public void Packages_come_from_nuget_org_alone()
    {
        var configuration = Configuration();

        var source = Assert.Single(OnlyAfterClear(configuration, "packageSources"));
        Assert.Equal("https://api.nuget.org/v3/index.json", source.Attribute("value")?.Value);
        var mapping = Assert.Single(OnlyAfterClear(configuration, "packageSourceMapping"));
        Assert.Equal(source.Attribute("key")?.Value, mapping.Attribute("key")?.Value);
        Assert.Equal("*", Assert.Single(mapping.Elements()).Attribute("pattern")?.Value);
        var audit = Assert.Single(OnlyAfterClear(configuration, "auditSources"));
        Assert.Equal(source.Attribute("value")?.Value, audit.Attribute("value")?.Value);
        Assert.Empty(OnlyAfterClear(configuration, "disabledPackageSources"));
    }

    [Fact]
    public void The_commands_choose_no_version_younger_than_three_days()
    {
        var configuration = Configuration();

        var source = Assert.Single(OnlyAfterClear(configuration, "packageSources"));
        Assert.Equal("72", source.Attribute("minPublishAgeHours")?.Value);
        Assert.Empty(configuration.Element("minPublishAgeExceptions")?.Elements() ?? []);
    }

    [Fact]
    public void No_other_configuration_of_the_repository_adds_a_source()
    {
        var root = ServerAssemblies.RepositoryRoot();
        var others = Directory.EnumerateDirectories(root)
            .Where(static d => Path.GetFileName(d) is "src" or "services" or "tests" or "tools")
            .SelectMany(static d => Directory.EnumerateFiles(d, "nuget.config", new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive }))
            .Where(static f => !f.Contains("node_modules", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f));

        Assert.Empty(others);
    }

    /// <summary>
    /// Reads the repository's <c>nuget.config</c>.
    /// </summary>
    /// <returns>Its root element.</returns>
    private static XElement Configuration()
        => XDocument.Load(Path.Combine(ServerAssemblies.RepositoryRoot(), "nuget.config")).Root!;

    /// <summary>
    /// The entries of a section that first clears what the machine's and the account's configurations add.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="section">The section's name.</param>
    /// <returns>The entries.</returns>
    private static List<XElement> OnlyAfterClear(XElement configuration, string section)
    {
        var entries = configuration.Element(section)?.Elements().ToList() ?? [];
        Assert.True(entries is [{ Name.LocalName: "clear" }, ..], $"{section} does not begin with <clear />.");
        return entries[1..];
    }
}
