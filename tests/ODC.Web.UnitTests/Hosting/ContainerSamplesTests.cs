using System.Text.Json;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The image and the compose files of <c>deploy/container</c> (docs/CONTAINERS.md): they run the versions the repository
/// pins, reuse the proxy's sample as it stands and turn no check of the cabinet off. Nothing is built or run here.
/// </summary>
public sealed class ContainerSamplesTests
{
    /// <summary>
    /// What would turn a check of the cabinet or a protection of the container off.
    /// </summary>
    private static readonly string[] Relaxed =
    [
        "ODC_ALLOW_ROOT", "ODC_ALLOW_OTHER_ACCOUNT", "SeparateRole", "DatabasesWithoutRoles", "CheckRevocation",
        "AdditionalTrustAnchors", "ASPNETCORE_ENVIRONMENT", "DOTNET_ENVIRONMENT", "privileged: true", "SYS_ADMIN", "docker.sock",
        "POSTGRES_HOST_AUTH_METHOD", "=trust",
    ];

    /// <summary>
    /// What only the trial may have.
    /// </summary>
    private static readonly string[] TrialOnly = ["PickupDirectory", "./trial", "db-socket", "build:", "Seed__"];

    [Fact]
    public void The_image_has_the_versions_the_repository_pins()
    {
        var image = Read("deploy/container/Dockerfile");
        using var sdk = JsonDocument.Parse(Read("global.json"));
        var version = sdk.RootElement.GetProperty("sdk").GetProperty("version").GetString();

        Assert.Contains($"mcr.microsoft.com/dotnet/sdk:{version}@sha256:", image, StringComparison.Ordinal);
        Assert.Contains($"mcr.microsoft.com/dotnet/aspnet:{RuntimeVersion.Minimum.ToString(3)}@sha256:", image, StringComparison.Ordinal);
        Assert.All(
            Lines(image).Where(static line => line.StartsWith("FROM ", StringComparison.Ordinal) && !line.StartsWith("FROM scratch ", StringComparison.Ordinal)),
            static line => Assert.Contains("@sha256:", line, StringComparison.Ordinal));
    }

    [Fact]
    public void The_trial_runs_the_database_and_the_proxy_the_build_server_checks()
    {
        var workflow = Read(".github/workflows/ci.yml");
        var images = Lines(Read("deploy/container/compose.yaml"))
            .Select(static line => line.Trim())
            .Where(static line => line.StartsWith("image: ", StringComparison.Ordinal) && line.Contains('@', StringComparison.Ordinal))
            .Select(static line => line["image: ".Length..])
            .ToList();

        Assert.Equal(2, images.Count);
        Assert.All(images, name => Assert.Contains(name, workflow, StringComparison.Ordinal));
    }

    [Fact]
    public void The_proxys_sample_still_has_the_lines_the_trial_changes()
    {
        var sample = Lines(Read("deploy/nginx/odc.conf"));

        Assert.Contains("    server 127.0.0.1:5000;", sample);
        Assert.Contains("    server_name odc.example.gov.ua;", sample);
        Assert.Contains("    access_log /var/log/nginx/odc.access.log odc;", sample);
        Assert.Contains("    ssl_certificate /etc/ssl/odc/fullchain.pem;", sample);
        Assert.Contains("    ssl_certificate_key /etc/ssl/odc/privkey.pem;", sample);
    }

    [Theory]
    [InlineData("deploy/container/Dockerfile")]
    [InlineData("deploy/container/compose.yaml")]
    [InlineData("deploy/container/compose.production.yaml")]
    public void Nothing_turns_a_check_off(string file)
    {
        // The image names the environment, and it is Production.
        var text = Read(file).Replace("ENV ASPNETCORE_ENVIRONMENT=Production ", "ENV ", StringComparison.Ordinal);

        Assert.All(Relaxed, relaxed => Assert.DoesNotContain(relaxed, text, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Production_takes_nothing_of_the_trial()
    {
        var production = Read("deploy/container/compose.production.yaml");

        Assert.All(TrialOnly, trial => Assert.DoesNotContain(trial, production, StringComparison.Ordinal));
        Assert.Contains("read_only: true", production, StringComparison.Ordinal);
        Assert.Contains("cap_drop: [ALL]", production, StringComparison.Ordinal);
        Assert.Contains("no-new-privileges:true", production, StringComparison.Ordinal);
    }

    /// <summary>
    /// Reads a file of the repository.
    /// </summary>
    /// <param name="path">Its path from the root.</param>
    /// <returns>The text.</returns>
    private static string Read(string path) => File.ReadAllText(Path.Combine(ServerAssemblies.RepositoryRoot(), path));

    /// <summary>
    /// The lines of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The lines, without their ends.</returns>
    private static List<string> Lines(string text) => [.. text.ReplaceLineEndings("\n").Split('\n')];
}
