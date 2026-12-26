namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The image of the processing service (services/processing/Dockerfile) stands on the same bases as the cabinet's.
/// </summary>
public sealed class ProcessingImageTests
{
    [Fact]
    public void Both_images_have_the_same_pinned_bases()
    {
        var cabinet = Bases("deploy/container/Dockerfile");
        var service = Bases("services/processing/Dockerfile");

        Assert.Equal(2, service.Count);
        Assert.All(service, name => Assert.Contains(name, cabinet));
        Assert.All(service, static name => Assert.Contains("@sha256:", name, StringComparison.Ordinal));
    }

    [Fact]
    public void The_service_runs_as_nobody_special_and_opens_one_port()
    {
        var lines = File.ReadAllLines(Path.Combine(ServerAssemblies.RepositoryRoot(), "services", "processing", "Dockerfile"));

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
