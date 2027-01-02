namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The images of the services (<c>services/*/Dockerfile</c>) stand on the same bases as the cabinet's.
/// </summary>
public sealed class ProcessingImageTests
{
    [Theory]
    [InlineData("processing")]
    [InlineData("gateway")]
    public void Every_image_has_the_same_pinned_bases(string name)
    {
        var cabinet = Bases("deploy/container/Dockerfile");
        var service = Bases($"services/{name}/Dockerfile");

        Assert.Equal(2, service.Count);
        Assert.All(service, image => Assert.Contains(image, cabinet));
        Assert.All(service, static image => Assert.Contains("@sha256:", image, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("processing")]
    [InlineData("gateway")]
    public void The_service_runs_as_nobody_special_and_opens_one_port(string name)
    {
        var lines = File.ReadAllLines(Path.Combine(ServerAssemblies.RepositoryRoot(), "services", name, "Dockerfile"));

        Assert.Equal("USER 1654:1654", Assert.Single(lines, static line => line.StartsWith("USER ", StringComparison.Ordinal)));
        Assert.Equal("EXPOSE 8443", Assert.Single(lines, static line => line.StartsWith("EXPOSE ", StringComparison.Ordinal)));
    }

    /// <summary>
    /// The images of .NET a file is built from.
    /// </summary>
    /// <param name="path">The file, from the root of the repository.</param>
    /// <returns>Their names with their digests.</returns>
    private static List<string> Bases(string path)
        =>
        [
            .. File.ReadLines(Path.Combine(ServerAssemblies.RepositoryRoot(), path))
                .Where(static line => line.StartsWith("FROM ", StringComparison.Ordinal))
                .SelectMany(static line => line.Split(' '))
                .Where(static word => word.StartsWith("mcr.microsoft.com/", StringComparison.Ordinal)),
        ];
}
