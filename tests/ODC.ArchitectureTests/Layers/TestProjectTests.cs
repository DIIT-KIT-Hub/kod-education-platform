using System.Text.Json;
using System.Xml.Linq;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// Every test project is run and named where it must be: in the solution, in the solution filter of the unit tests (CI
/// builds and runs what it lists, and measures their coverage) and among the assemblies that see the server's internals.
/// </summary>
public sealed class TestProjectTests
{
    /// <summary>
    /// The projects the filter of the unit tests leaves out: the shared support holds no tests, the integration tests
    /// are a run of their own.
    /// </summary>
    private static readonly HashSet<string> OutsideTheFilter = ["ODC.Testing", "ODC.IntegrationTests"];

    [Fact]
    public void Every_test_project_is_in_the_solution()
    {
        var listed = XDocument.Load(Path.Combine(ServerAssemblies.RepositoryRoot(), "OrganizationalDocumentsCabinet.slnx"))
            .Descendants("Project")
            .Select(static p => p.Attribute("Path")!.Value)
            .Where(static p => p.StartsWith("tests/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Projects().Order(StringComparer.Ordinal), listed);
    }

    [Fact]
    public void The_filter_of_the_unit_tests_lists_every_project_of_tests_but_the_integration_tests()
    {
        using var filter = JsonDocument.Parse(File.ReadAllText(Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "UnitTests.slnf")));
        var listed = filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray()
            .Select(static p => p.GetString()!)
            .Order(StringComparer.Ordinal);

        Assert.Equal(Projects().Where(static p => !OutsideTheFilter.Contains(Path.GetFileNameWithoutExtension(p))).Order(StringComparer.Ordinal), listed);
    }

    [Fact]
    public void The_friends_of_the_server_are_exactly_the_test_projects()
    {
        var friends = XDocument.Load(Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "TestAssemblies.props"))
            .Descendants("InternalsVisibleTo")
            .Select(static f => f.Attribute("Include")!.Value)
            .Order(StringComparer.Ordinal);

        Assert.Equal(Projects().Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal), friends);
    }

    /// <summary>
    /// The project files of the test projects, as the solution writes them (relative to the repository's root, with slashes).
    /// </summary>
    /// <returns>The paths.</returns>
    private static IEnumerable<string> Projects()
    {
        var root = ServerAssemblies.RepositoryRoot();
        return ServerAssemblies.TestProjects().Select(p => Path.GetRelativePath(root, Path.Combine(p, Path.GetFileName(p) + ".csproj")).Replace('\\', '/'));
    }
}
