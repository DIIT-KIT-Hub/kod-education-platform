using System.Text.RegularExpressions;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The compose files of <c>deploy/stack</c>, the cabinet split into a web process, a worker and the processing service: what
/// each container may reach, hold and write. They are read as text by their indentation, two spaces a level; nothing is built
/// or run here.
/// </summary>
public sealed partial class StackSamplesTests
{
    /// <summary>
    /// The file every deployment of the stack begins with.
    /// </summary>
    private const string Main = "compose.yaml";

    /// <summary>
    /// The servers for tests alone.
    /// </summary>
    private const string Companions = "compose.companions.yaml";

    /// <summary>
    /// The files a deployment for people may take.
    /// </summary>
    private static readonly string[] Production = [Main, "compose.scan.yaml", "compose.logs.yaml", "compose.small.yaml"];

    /// <summary>
    /// The images built from this repository, which no registry has: every other image is pinned.
    /// </summary>
    private static readonly string[] BuiltHere = ["${ODC_IMAGE:-odc:stack}", "${ODC_PROCESSING_IMAGE:-odc-processing:stack}"];

    /// <summary>
    /// The ports that may be published: the site, and two for this machine alone.
    /// </summary>
    private static readonly string[] PublishedPorts = ["${ODC_BIND:-127.0.0.1}:443:443", "127.0.0.1:5601:5601", "127.0.0.1:24224:24224"];

    /// <summary>
    /// What would turn a check of the cabinet or a protection of a container off.
    /// </summary>
    private static readonly string[] Relaxed =
    [
        "ODC_ALLOW_ROOT", "ODC_ALLOW_OTHER_ACCOUNT", "SeparateRole", "DatabasesWithoutRoles", "CheckRevocation",
        "AdditionalTrustAnchors", "ASPNETCORE_ENVIRONMENT", "DOTNET_ENVIRONMENT", "privileged:", "SYS_ADMIN", "docker.sock",
        "POSTGRES_HOST_AUTH_METHOD", "=trust", "network_mode: host", "pid: host", "WhenUnavailable: Accept", "UseTls: \"false\"",
    ];

    /// <summary>
    /// The networks of every container, or none.
    /// </summary>
    private static readonly Dictionary<string, string[]> Networks = new(StringComparer.Ordinal)
    {
        ["setup"] = [],
        ["db"] = [],
        ["migrate"] = [],
        ["web"] = ["edge", "bus", "live", "proc", "scan", "egress-web"],
        ["worker"] = ["bus", "live", "proc", "egress-worker"],
        ["processing"] = ["proc"],
        ["rabbitmq"] = ["bus"],
        ["valkey"] = ["live"],
        ["clamd"] = ["scan"],
        ["freshclam"] = ["egress-av"],
        ["opensearch"] = ["logs"],
        ["opensearch-init"] = ["logs"],
        ["fluent-bit"] = ["logs"],
        ["dashboards"] = ["logs", "egress-dashboards"],
        ["proxy"] = ["edge"],
    };

    [Theory]
    [InlineData(Main)]
    [InlineData(Companions)]
    public void Every_image_of_another_publisher_is_pinned(string file)
    {
        var images = Lines(file)
            .Select(static line => line.Trim())
            .Where(static line => line.StartsWith("image: ", StringComparison.Ordinal))
            .Select(static line => Anchor().Replace(line["image: ".Length..], string.Empty))
            .Where(static image => !image.StartsWith('*') && !BuiltHere.Contains(image, StringComparer.Ordinal))
            .ToList();

        Assert.NotEmpty(images);
        Assert.All(images, static image => Assert.True(PinnedImage().IsMatch(image), $"{image} needs an exact tag and a digest: name:1.2.3@sha256:…"));
    }

    [Fact]
    public void The_images_built_here_are_never_looked_up_in_a_registry()
    {
        var text = Read(Main);

        Assert.All(BuiltHere, image => Assert.Contains($"  image: {image}\n", text, StringComparison.Ordinal));
        Assert.Equal(BuiltHere.Length, Lines(Main).Count(static line => line.Trim() == "pull_policy: never"));
    }

    [Fact]
    public void Only_the_site_and_two_ports_of_this_machine_are_published()
    {
        var published = Production
            .SelectMany(static file => Services(file).Values)
            .SelectMany(static service => Items(service, "ports"))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(PublishedPorts.Order(StringComparer.Ordinal), published);
    }

    [Fact]
    public void Every_container_is_in_its_networks_alone()
    {
        var services = Services(Main);

        Assert.Equal(Networks.Keys.Order(StringComparer.Ordinal), services.Keys.Order(StringComparer.Ordinal));
        Assert.All(services, static service => Assert.Equal(Networks[service.Key], Names(service.Value, "networks")));
        Assert.All(
            services.Where(static service => Networks[service.Key].Length == 0),
            static service => Assert.Contains("    network_mode: none", service.Value));
    }

    [Theory]
    [InlineData(Main)]
    [InlineData("compose.logs.yaml")]
    public void Every_network_without_a_way_out_is_internal(string file)
    {
        var networks = Section(file, "networks");
        var names = networks.Where(static line => Level(line) == 2 && !IsComment(line)).ToList();

        Assert.NotEmpty(names);
        Assert.All(
            names.Where(static line => line.Trim() != "edge:" && !line.TrimStart().StartsWith("egress-", StringComparison.Ordinal)),
            static line => Assert.EndsWith(": { internal: true }", line, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_container_is_read_only_without_capabilities_and_bounded()
    {
        var hardening = Block(Lines(Main), "x-hardening: &hardening");

        Assert.Contains("  cap_drop: [ALL]", hardening);
        Assert.Contains("  security_opt: [\"no-new-privileges:true\"]", hardening);
        Assert.Contains("  read_only: true", hardening);
        Assert.All(Services(Main), static service =>
        {
            Assert.Contains(service.Value, static line => line.StartsWith("    <<: ", StringComparison.Ordinal) && line.Contains("*hardening", StringComparison.Ordinal));
            Assert.Contains(service.Value, static line => line.StartsWith("    mem_limit: ", StringComparison.Ordinal));
            Assert.DoesNotContain(service.Value, static line => line.Trim() == "read_only: false");
        });
    }

    [Fact]
    public void Only_the_setup_and_the_proxy_have_capabilities()
    {
        var holders = Services(Main)
            .Where(static service => service.Value.Exists(static line => line.StartsWith("    cap_add:", StringComparison.Ordinal)))
            .Select(static service => service.Key);

        Assert.Equal(["proxy", "setup"], holders.Order(StringComparer.Ordinal));
        Assert.Contains("    user: \"0:0\"", Services(Main)["setup"]);
        Assert.DoesNotContain(
            Services(Main).Where(static service => service.Key != "setup").SelectMany(static service => service.Value),
            static line => line.StartsWith("    user: \"0", StringComparison.Ordinal));
    }

    [Fact]
    public void No_variable_holds_a_secret()
    {
        var variables = Production.Append(Companions)
            .SelectMany(static file => Lines(file))
            .Where(static line => !IsComment(line))
            .Select(static line => Variable().Match(line))
            .Where(static match => match.Success && SecretName().IsMatch(match.Groups["name"].Value))
            .Select(static match => match.Groups["value"].Value)
            .ToList();

        // A name of a secret is given a file, never a value: { file: … } or a path.
        Assert.NotEmpty(variables);
        Assert.All(variables, static value => Assert.True(
            value.StartsWith("{ file: ", StringComparison.Ordinal) || value.StartsWith('/'),
            $"A secret stands in a variable: {value}"));
    }

    [Fact]
    public void The_two_processes_hold_only_what_they_need()
    {
        var services = Services(Main);
        var web = string.Join('\n', services["web"].Where(static line => !IsComment(line)));
        var worker = string.Join('\n', services["worker"].Where(static line => !IsComment(line)));

        Assert.DoesNotContain("smtp_password", web, StringComparison.Ordinal);
        Assert.DoesNotContain("Email__Password", web, StringComparison.Ordinal);
        Assert.DoesNotContain("telegram_token", web, StringComparison.Ordinal);
        Assert.Contains("jwt_signing_key", web, StringComparison.Ordinal);
        Assert.Contains("smtp_password", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("jwt", worker, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("worker_broker_password", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("worker_", web, StringComparison.Ordinal);
        Assert.DoesNotContain("web_", worker, StringComparison.Ordinal);
    }

    [Fact]
    public void The_processes_have_their_roles_and_ways_of_delivery()
    {
        var services = Services(Main);
        var shared = Block(Lines(Main), "x-odc-environment: &odc-environment");

        Assert.Contains("      Hosting__Role: Web", services["web"]);
        Assert.Contains("      Outbox__Delivery: Broker", services["web"]);
        Assert.Contains("      Broker__UserName: odc_web", services["web"]);
        Assert.Contains("      Hosting__Role: Worker", services["worker"]);
        Assert.Contains("      Outbox__Delivery: Inline", services["worker"]);
        Assert.Contains("      Broker__UserName: odc_worker", services["worker"]);
        Assert.Contains("  Organizations__Servers: \"1\"", shared);
        Assert.Contains("  Organizations__Processes: \"2\"", shared);
        Assert.Contains("  Seed__DemoData: \"false\"", shared);

        // The cabinet comes back after a restart of the machine: "on-failure" leaves a process that was stopped well down.
        Assert.Contains("  restart: unless-stopped", Block(Lines(Main), "x-odc-process: &odc-process"));
        Assert.Contains("  Organizations__BackupRootShared: \"true\"", shared);
        Assert.All(["web", "worker"], name => Assert.Contains("    <<: [*hardening, *odc-image, *odc-process]", services[name]));
        Assert.All(["web", "worker"], name => Assert.DoesNotContain(services[name], static line => line.StartsWith("    restart:", StringComparison.Ordinal)));
        Assert.Contains("      migrate: { condition: service_completed_successfully }", services["web"]);
        Assert.Contains("    depends_on: *odc-dependencies", services["worker"]);
    }

    [Fact]
    public void Requests_reach_the_web_process_only_through_the_proxy()
    {
        var services = Services(Main);

        // The web process stands in the networks of the servers it calls. Listening on every address it took requests
        // from each of them, past the proxy and its limits (the test of the stack, 2026-12-26).
        Assert.Contains("      ASPNETCORE_HTTP_PORTS: \"\"", services["web"]);
        Assert.Contains("      ASPNETCORE_URLS: http://127.0.0.1:8080;http://${ODC_EDGE_NETWORK:-172.30.97}.20:8080", services["web"]);
        Assert.Contains("        ipv4_address: ${ODC_EDGE_NETWORK:-172.30.97}.20", services["web"]);
        Assert.Contains("      ReverseProxy__KnownProxies__0: ${ODC_EDGE_NETWORK:-172.30.97}.10", services["web"]);
        Assert.Contains("        ipv4_address: ${ODC_EDGE_NETWORK:-172.30.97}.10", services["proxy"]);

        // The worker answers nothing but its own health check.
        Assert.Contains("      ASPNETCORE_HTTP_PORTS: \"\"", services["worker"]);
        Assert.Contains("      ASPNETCORE_URLS: http://127.0.0.1:8081", services["worker"]);
    }

    [Fact]
    public void Only_the_two_processes_of_the_cabinet_may_ask_the_processing_service()
    {
        // The service keeps its own default at every place of the list that no setting takes. The web process sends images
        // and .docx files, the worker the scans it indexes, each with a certificate of its own.
        var services = Services(Main);
        var clients = services["processing"].Where(static line => line.Contains("Tls__AllowedClients__", StringComparison.Ordinal));

        Assert.Equal(["      Tls__AllowedClients__0: odc-web", "      Tls__AllowedClients__1: odc-worker"], clients);
        Assert.Contains("      - source: web_client_key", services["web"]);
        Assert.Contains("      - source: worker_client_key", services["worker"]);
        Assert.Contains("  worker_client_key: { file: \"${ODC_STATE:-./state}/tls/worker.key\" }", Lines(Main));

        // The recognition of scans is asked for, never on by itself.
        Assert.Contains("      Documents__Search__Recognition__Enabled: ${ODC_RECOGNITION:-false}", services["worker"]);
        Assert.Contains("ODC_RECOGNITION=false", Lines("env.example"));
    }

    [Fact]
    public void The_scanner_is_told_to_the_web_process_only_with_its_profile()
    {
        Assert.DoesNotContain("Storage__Antivirus__", Read(Main), StringComparison.Ordinal);
        Assert.Contains("      Storage__Antivirus__Host: clamd", Services("compose.scan.yaml")["web"]);
        Assert.Contains("      Storage__Antivirus__WhenUnavailable: Refuse", Services("compose.scan.yaml")["web"]);
        Assert.All(["clamd", "freshclam"], static name => Assert.Contains("    profiles: [scan]", Services(Main)[name]));
    }

    [Fact]
    public void Only_containers_without_the_cabinets_data_send_their_console()
    {
        var senders = Services("compose.logs.yaml")
            .Where(static service => service.Value.Contains("      driver: fluentd"))
            .ToList();

        // odc.lua drops every other tag; a statement in the log of the database may hold data.
        Assert.Equal(["clamd", "proxy", "rabbitmq", "valkey"], senders.Select(static service => service.Key).Order(StringComparer.Ordinal));
        Assert.All(senders, static service => Assert.Contains($"      options: {{ <<: *forward, tag: {service.Key} }}", service.Value));
        Assert.DoesNotContain("fluentd", Read(Main), StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_names_the_companions()
    {
        Assert.All(Production, static file => Assert.DoesNotContain("companion", Read(file), StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("companion", Read("env.example"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NEVER", Read(Companions), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Main)]
    [InlineData("compose.scan.yaml")]
    [InlineData("compose.logs.yaml")]
    [InlineData("compose.small.yaml")]
    [InlineData(Companions)]
    public void Nothing_turns_a_check_off(string file)
    {
        var text = Read(file);

        Assert.All(Relaxed, relaxed => Assert.DoesNotContain(relaxed, text, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_broker_gives_each_process_its_own_rights()
    {
        // As the here-document writes them: four backslashes give the two of JSON.
        var setup = Read("stack-setup.sh");

        var web = """
                  "user": "odc_web", "vhost": "odc",
                  "configure": "^odc\\\\.signals\\\\..*\$",
                  "write": "^(odc\\\\.outbox|odc\\\\.signals(\\\\..*)?)\$",
                  "read": "^odc\\\\.signals(\\\\..*)?\$"
            """.ReplaceLineEndings("\n");
        Assert.Contains(web, setup, StringComparison.Ordinal);
        var worker = """
                  "user": "odc_worker", "vhost": "odc",
                  "configure": "^odc\\\\.signals\\\\..*\$",
                  "write": "^odc\\\\.signals(\\\\..*)?\$",
                  "read": "^(odc\\\\.outbox\\\\.deliver|odc\\\\.signals(\\\\..*)?)\$"
            """.ReplaceLineEndings("\n");
        Assert.Contains(worker, setup, StringComparison.Ordinal);
    }

    /// <summary>
    /// An anchor before a value.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("^&[a-z-]+ ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Anchor();

    /// <summary>
    /// An image with a version and a digest.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^[a-z0-9./-]+:v?[0-9]+\.[0-9][A-Za-z0-9.-]*@sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PinnedImage();

    /// <summary>
    /// A name with a value on one line.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^\s+(?<name>[A-Za-z][A-Za-z0-9_]*): (?<value>\S.*)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Variable();

    /// <summary>
    /// The name of a setting that holds a secret.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("password|secret_?key|access_?key|token$|connectionstring|private_?key", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SecretName();

    /// <summary>
    /// Reads a file of the stack.
    /// </summary>
    /// <param name="file">Its name in <c>deploy/stack</c>.</param>
    /// <returns>The text, its lines ending alike on every system.</returns>
    private static string Read(string file) =>
        File.ReadAllText(Path.Combine(ServerAssemblies.RepositoryRoot(), "deploy", "stack", file)).ReplaceLineEndings("\n");

    /// <summary>
    /// The lines of a file of the stack.
    /// </summary>
    /// <param name="file">Its name in <c>deploy/stack</c>.</param>
    /// <returns>The lines, without their ends.</returns>
    private static List<string> Lines(string file) => [.. Read(file).Split('\n')];

    /// <summary>
    /// The containers of a file.
    /// </summary>
    /// <param name="file">Its name in <c>deploy/stack</c>.</param>
    /// <returns>The lines of each container by its name.</returns>
    private static Dictionary<string, List<string>> Services(string file)
    {
        var section = Section(file, "services");
        return section
            .Where(static line => Level(line) == 2 && !IsComment(line))
            .ToDictionary(static line => line.Trim().TrimEnd(':'), line => Block(section, line), StringComparer.Ordinal);
    }

    /// <summary>
    /// A part of the first level of a file.
    /// </summary>
    /// <param name="file">Its name in <c>deploy/stack</c>.</param>
    /// <param name="name">The name of the part.</param>
    /// <returns>Its lines.</returns>
    private static List<string> Section(string file, string name) => Block(Lines(file), $"{name}:");

    /// <summary>
    /// What stands under a line: the lines after it that are indented further, and the empty ones between them.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="head">The line itself.</param>
    /// <returns>The lines under it.</returns>
    private static List<string> Block(List<string> lines, string head)
    {
        var start = lines.IndexOf(head);
        Assert.True(start >= 0, $"There is no line \"{head}\".");

        var level = Level(head);
        return [.. lines.Skip(start + 1).TakeWhile(line => line.Length == 0 || Level(line) > level)];
    }

    /// <summary>
    /// The items of a list of a container, one a line.
    /// </summary>
    /// <param name="service">The container's lines.</param>
    /// <param name="name">The name of the list.</param>
    /// <returns>The items without quotes; nothing when the container has no such list.</returns>
    private static IEnumerable<string> Items(List<string> service, string name)
    {
        var head = $"    {name}:";
        return service.Contains(head)
            ? Block(service, head).Where(static line => line.TrimStart().StartsWith("- ", StringComparison.Ordinal)).Select(static line => line.Trim()[2..].Trim('"'))
            : [];
    }

    /// <summary>
    /// The names a container gives in brackets on one line or as keys.
    /// </summary>
    /// <param name="service">The container's lines.</param>
    /// <param name="name">What they are the names of.</param>
    /// <returns>The names; nothing when the container has none.</returns>
    private static List<string> Names(List<string> service, string name)
    {
        var inline = service.Find(line => line.StartsWith($"    {name}: [", StringComparison.Ordinal));
        if (inline is not null)
        {
            return [.. inline[(inline.IndexOf('[', StringComparison.Ordinal) + 1)..].TrimEnd(']').Split(", ")];
        }

        var head = $"    {name}:";
        return service.Contains(head)
            ? [.. Block(service, head).Where(static line => Level(line) == 6 && !IsComment(line)).Select(static line => line.Trim().Split(':')[0])]
            : [];
    }

    /// <summary>
    /// How far a line is indented.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The number of spaces before its text.</returns>
    private static int Level(string line) => line.Length - line.TrimStart(' ').Length;

    /// <summary>
    /// Whether a line is a comment.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true"/> for a comment.</returns>
    private static bool IsComment(string line) => line.TrimStart().StartsWith('#');
}
