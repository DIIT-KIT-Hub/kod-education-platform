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

        Assert.Equal(2, sample.Count(static line => line == "    server 127.0.0.1:5000;"));
        Assert.Contains("upstream odc_auth {", sample);
        Assert.Contains("    server_name odc.example.gov.ua;", sample);
        Assert.Contains("    access_log /var/log/nginx/odc.access.log odc;", sample);
        Assert.Contains("    ssl_certificate /etc/ssl/odc/fullchain.pem;", sample);
        Assert.Contains("    ssl_certificate_key /etc/ssl/odc/privkey.pem;", sample);

        // Both scripts leave the rest as it is, and neither proxy may ask a name server.
        Assert.DoesNotContain(sample, static line => line.TrimStart().StartsWith("resolver ", StringComparison.Ordinal) || line.Contains(" resolve;", StringComparison.Ordinal));
    }

    [Fact]
    public void The_proxys_sample_sends_the_photo_to_the_web_process_before_the_rest_of_the_profile_leaves_it()
    {
        var sample = Lines(Read("deploy/nginx/odc.conf"));
        var photo = sample.IndexOf("    location ~* ^(/o/[^/]+)?/api/v1/profile/photo/?$ { proxy_pass http://odc; }");
        var signIn = sample.IndexOf("    location ~* ^(/o/[^/]+)?/api/v1/(auth|profile|sign-in-providers)(/|$) { proxy_pass http://odc_auth; }");

        // The first regular expression that matches wins.
        Assert.True(photo >= 0, "The photo has no address of its own.");
        Assert.True(signIn > photo, "The addresses of the authentication server stand after the photo's.");
    }

    [Theory]
    [InlineData("deploy/container/proxy-start.sh", "ODC_CABINET_ADDRESS")]
    [InlineData("deploy/stack/nginx/proxy-start.sh", "ODC_AUTH_ADDRESS", "ODC_WEB_ADDRESS")]
    public void Both_proxies_name_their_upstreams_by_an_address_and_ask_no_name_server(string script, params string[] addresses)
    {
        // Docker's DNS server passes a name it does not know yet to the resolver of the machine: right after a restart of
        // Docker the stack's proxy sent requests, cookies and all, to an address of the internet (the test of the stack,
        // 2026-12-26). So an upstream holds an address the script checked, in the order of the rules: the authentication
        // server's own first, since the general one takes every line that is left.
        const string Replaced = "s/^    server 127\\.0\\.0\\.1:5000;\\$/";
        var code = Lines(Read(script)).Where(static line => !line.TrimStart().StartsWith('#')).ToList();
        var written = code
            .Where(static line => line.Contains(Replaced, StringComparison.Ordinal))
            .Select(static line => line[(line.IndexOf(Replaced, StringComparison.Ordinal) + Replaced.Length)..]);

        Assert.Equal(addresses.Select(static address => $"    server ${address}:8080;/\" \\"), written);

        // Each is refused unless it is an IPv4 address: a name there would be asked of the name server by nginx itself.
        Assert.Contains(code, static line => line.TrimStart().StartsWith("if ! ipv4 \"$", StringComparison.Ordinal));
        Assert.All(addresses, address => Assert.Contains(code, line => line.Contains($"\"${{{address}:-}}\"", StringComparison.Ordinal)));
        Assert.Contains("        '' | *[!0-9.]* | .* | *. | *..* | *.*.*.*.* | *[0-9][0-9][0-9][0-9]*) return 1 ;;", code);
        if (addresses.Length > 1)
        {
            Assert.Contains($"    -e \"/^upstream odc_auth {{\\$/,/^}}\\$/ {Replaced}    server ${addresses[0]}:8080;/\" \\", code);
        }

        // No resolver, zone of resolved servers or name of a container; the one line that says "resolve" refuses a
        // configuration that would ask a name server.
        Assert.Equal(
            ["if grep -q -e '^ *resolver ' -e ' resolve;' \"$target\" \\"],
            code.Where(static line => line.Contains("resolve", StringComparison.Ordinal)));
        Assert.All(
            ["127.0.0.11", "zone ", "odc:8080", "web:8080", "auth:8080"],
            name => Assert.DoesNotContain(code, line => line.Contains(name, StringComparison.Ordinal)));
        Assert.Contains("    || grep -E '^ +server [^ ;]+;' \"$target\" | grep -q -v -E '^ +server ([0-9]{1,3}\\.){3}[0-9]{1,3}:[0-9]+;$'; then", code);
    }

    [Fact]
    public void The_trials_cabinet_has_the_address_its_proxy_is_given()
    {
        var trial = Lines(Read("deploy/container/compose.yaml"));

        // Below the half of the network Docker hands out, so no other container takes it.
        Assert.Contains("        ipv4_address: ${ODC_NETWORK:-172.30.87}.20", trial);
        Assert.Contains("      ODC_CABINET_ADDRESS: ${ODC_NETWORK:-172.30.87}.20", trial);
        Assert.Contains("          ip_range: ${ODC_NETWORK:-172.30.87}.128/25", trial);
        Assert.DoesNotContain("    networks: [front]", trial);
    }

    [Fact]
    public void The_proxys_own_refusal_answers_as_the_applications_does()
    {
        var sample = Lines(Read("deploy/nginx/odc.conf"));

        // The client waits for the moment a 429 names and reads its code: nginx's own page has neither.
        Assert.Contains("    error_page 429 @odc_too_many_requests;", sample);
        Assert.Contains("        default_type application/problem+json;", sample);
        Assert.Contains("        add_header Retry-After 5 always;", sample);
        Assert.Contains(sample, static line => line.StartsWith("        return 429 '{", StringComparison.Ordinal) && line.Contains("\"code\":\"too_many_requests\"", StringComparison.Ordinal));
    }

    [Fact]
    public void The_proxys_sample_logs_neither_the_code_of_a_printed_copy_nor_the_parameters_of_a_request()
    {
        var sample = Read("deploy/nginx/odc.conf");
        var format = Assert.Single(Lines(sample), static line => line.StartsWith("log_format ", StringComparison.Ordinal));

        // The rule itself is tried on addresses in LogStackSamplesTests: both proxies have the same one.
        Assert.Equal(MapOfLoggedAddresses(Read("deploy/stack/nginx/log-format.conf")), MapOfLoggedAddresses(sample));
        Assert.StartsWith("log_format odc ", format, StringComparison.Ordinal);
        Assert.Contains("\"$request_method $odc_logged_uri $server_protocol\"", format, StringComparison.Ordinal);
        Assert.All(
            ["$request ", "$request\"", "$request_uri", "$uri", "$document_uri", "$args", "$query_string", "$http_referer", "$http_cookie"],
            variable => Assert.DoesNotContain(variable, format, StringComparison.Ordinal));
        Assert.All(
            Lines(sample).Select(static line => line.Trim()).Where(static line => line.StartsWith("access_log ", StringComparison.Ordinal) && line != "access_log off;"),
            static line => Assert.EndsWith(" odc;", line, StringComparison.Ordinal));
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
    /// The map that masks the addresses of a proxy's log.
    /// </summary>
    /// <param name="configuration">The configuration of the proxy.</param>
    /// <returns>The lines of the map.</returns>
    private static List<string> MapOfLoggedAddresses(string configuration)
    {
        var map = Lines(configuration)
            .SkipWhile(static line => line != "map $uri $odc_logged_uri {")
            .TakeWhile(static line => line != "}")
            .ToList();
        Assert.Equal(3, map.Count);
        return map;
    }

    /// <summary>
    /// The lines of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The lines, without their ends.</returns>
    private static List<string> Lines(string text) => [.. text.ReplaceLineEndings("\n").Split('\n')];
}
