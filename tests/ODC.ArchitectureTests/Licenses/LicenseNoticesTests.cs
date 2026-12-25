namespace ODC.ArchitectureTests.Licenses;

/// <summary>
/// The licenses of what ships with the application (review L45): the LGPL texts of libvips and the native libraries
/// NetVips.Native bundles are in the repository, named by <c>THIRD-PARTY-NOTICES.md</c>, linked from the README and
/// published with the host.
/// </summary>
public sealed class LicenseNoticesTests
{
    [Fact]
    public void The_notices_name_the_native_image_libraries_and_point_to_license_texts_that_exist()
    {
        var root = RepositoryRoot();
        var notices = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md"));

        foreach (var library in (string[])["libvips", "glib", "libheif", "librsvg", "pango", "fribidi", "libexif", "cairo", "aom"])
        {
            Assert.Contains(library, notices, StringComparison.Ordinal);
        }

        foreach (var text in (string[])["licenses/LGPL-2.1.txt", "licenses/LGPL-3.0.txt", "licenses/GPL-3.0.txt", "licenses/MPL-1.1.txt"])
        {
            Assert.Contains(text, notices, StringComparison.Ordinal);
            var file = Path.Combine(root, text.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(file), $"{text} is named by THIRD-PARTY-NOTICES.md but missing.");
        }

        Assert.Contains("GNU LESSER GENERAL PUBLIC LICENSE", File.ReadAllText(Path.Combine(root, "licenses", "LGPL-2.1.txt")), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GNU GENERAL PUBLIC LICENSE", File.ReadAllText(Path.Combine(root, "licenses", "GPL-3.0.txt")), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Version 3", File.ReadAllText(Path.Combine(root, "licenses", "LGPL-3.0.txt")), StringComparison.Ordinal);
        Assert.Contains("MOZILLA PUBLIC LICENSE", File.ReadAllText(Path.Combine(root, "licenses", "MPL-1.1.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public void The_readme_links_the_notices_and_the_host_publishes_them_with_the_license_texts()
    {
        var root = RepositoryRoot();

        Assert.Contains("THIRD-PARTY-NOTICES.md", File.ReadAllText(Path.Combine(root, "README.md")), StringComparison.Ordinal);
        var project = File.ReadAllText(Path.Combine(root, "src", "ODC.Web", "ODC.Web.csproj"));
        foreach (var published in (string[])[@"..\..\THIRD-PARTY-NOTICES.md", @"..\..\LICENSE", @"..\..\licenses\*.txt"])
        {
            var line = project.Split('\n').SingleOrDefault(l => l.Contains(published, StringComparison.Ordinal));
            Assert.True(line is not null, $"ODC.Web.csproj does not include {published}.");
            Assert.Contains("CopyToPublishDirectory=\"PreserveNewest\"", line, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_native_package_the_server_ships_is_covered_by_the_notices()
    {
        var root = RepositoryRoot();
        var projects = string.Concat(((string[])["ODC.Platform", "ODC.Processing.Core"]).Select(name => File.ReadAllText(Path.Combine(root, "src", name, name + ".csproj")) + "\n"));
        var notices = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md"));

        // A native package added later must be named in the notices before it ships.
        var natives = projects.Split('\n').Where(static l => l.Contains("PackageReference", StringComparison.Ordinal) && l.Contains(".Native", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(natives);
        foreach (var line in natives)
        {
            var name = line[(line.IndexOf("Include=\"", StringComparison.Ordinal) + 9)..];
            name = name[..name.IndexOf('"', StringComparison.Ordinal)];
            Assert.Contains(name, notices, StringComparison.Ordinal);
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
}
