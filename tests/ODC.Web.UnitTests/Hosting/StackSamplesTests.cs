using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The compose files of <c>deploy/stack</c>, the cabinet split into an authentication server, a web process, a worker, the
/// processing service and the notification gateway: what each container may reach, hold and write. They are read as text by their indentation, two spaces a level; nothing is built
/// or run here.
/// </summary>
public sealed partial class StackSamplesTests
{
    /// <summary>
    /// The file every deployment of the stack begins with.
    /// </summary>
    private const string Main = "compose.yaml";

    /// <summary>
    /// The file that tells the cabinet of the notification gateway.
    /// </summary>
    private const string Gateway = "compose.gateway.yaml";

    /// <summary>
    /// The servers for tests alone.
    /// </summary>
    private const string Companions = "compose.companions.yaml";

    /// <summary>
    /// The files a deployment for people may take.
    /// </summary>
    private static readonly string[] Production = [Main, Gateway, "compose.scan.yaml", "compose.logs.yaml", "compose.small.yaml"];

    /// <summary>
    /// The images built from this repository, which no registry has: every other image is pinned.
    /// </summary>
    private static readonly string[] BuiltHere = ["${ODC_IMAGE:-odc:stack}", "${ODC_PROCESSING_IMAGE:-odc-processing:stack}", "${ODC_GATEWAY_IMAGE:-odc-gateway:stack}"];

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
        ["auth"] = ["edge", "bus", "live", "auth-link", "egress-auth"],
        ["web"] = ["edge", "bus", "live", "proc", "scan", "auth-link", "egress-web"],
        ["worker"] = ["bus", "live", "proc", "gate", "egress-worker"],
        ["processing"] = ["proc"],
        ["gateway"] = ["gate", "egress-gateway"],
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

    [Fact]
    public void The_database_listens_on_its_socket_alone()
    {
        // Security test S4-F2: the image's pg_hba.conf ends with a rule for every address and the socket is open to
        // every account of its volume (the cabinet runs under another one). Both are harmless only while nothing listens
        // on a network and every local connection proves a password.
        var database = string.Join('\n', Services(Main)["db"]) + "\n";

        Assert.Contains("    network_mode: none", database);
        Assert.Contains("      - --listen_addresses=\n", database, StringComparison.Ordinal);
        Assert.Contains("--auth-local=scram-sha-256 --auth-host=scram-sha-256", database);
        Assert.DoesNotContain("ports:", database);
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
            line => Assert.True(
                line.EndsWith(": { internal: true }", StringComparison.Ordinal) || Block(networks, line).Contains("    internal: true"),
                $"{line.Trim()} has a way out."));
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
    public void The_three_processes_hold_only_what_they_need()
    {
        var services = Services(Main);
        var auth = Settings(services["auth"]);
        var web = Settings(services["web"]);
        var worker = Settings(services["worker"]);

        Assert.DoesNotContain("smtp_password", web, StringComparison.Ordinal);
        Assert.DoesNotContain("Email__Password", web, StringComparison.Ordinal);
        Assert.Contains("smtp_password", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("jwt", worker, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("worker_broker_password", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("worker_", web, StringComparison.Ordinal);
        Assert.DoesNotContain("web_", worker, StringComparison.Ordinal);
        Assert.DoesNotContain("auth_", web, StringComparison.Ordinal);
        Assert.DoesNotContain("auth_", worker, StringComparison.Ordinal);

        // It queues e-mail and opens no file of a person: neither the mail server's account nor the processing service.
        Assert.All(["smtp_password", "telegram_token", "web_", "worker_", "Processing__"], name => Assert.DoesNotContain(name, auth, StringComparison.Ordinal));
        Assert.Contains("auth_broker_password", auth, StringComparison.Ordinal);
        Assert.Contains("auth_backplane", auth, StringComparison.Ordinal);

        // No process of the cabinet holds the token of the bot: the gateway alone does, and nothing of the cabinet.
        Assert.Equal(["gateway"], services.Where(static service => Settings(service.Value).Contains("telegram_token", StringComparison.Ordinal)).Select(static service => service.Key));
        Assert.Equal(["gateway_key", "telegram_token"], services["gateway"].Where(static line => KeyOrToken().IsMatch(line)).Select(static line => line.Trim()["- source: ".Length..]));
        Assert.DoesNotContain("odc-data", Settings(services["gateway"]), StringComparison.Ordinal);
        Assert.DoesNotContain("db-socket", Settings(services["gateway"]), StringComparison.Ordinal);
        Assert.All(Production, static file => Assert.DoesNotContain("Telegram__BotToken:", Read(file), StringComparison.Ordinal));
    }

    [Fact]
    public void The_gateway_is_told_to_the_cabinet_only_with_its_profile()
    {
        var gateway = Services(Main)["gateway"];
        var web = Settings(Services(Gateway)["web"]);
        var worker = Services(Gateway)["worker"];

        Assert.Contains("    profiles: [gateway]", gateway);
        Assert.DoesNotContain("Gateway__", Read(Main), StringComparison.Ordinal);
        Assert.DoesNotContain("Notifications__Telegram__", Read(Main), StringComparison.Ordinal);
        Assert.Contains("      Gateway__Url: https://gateway:8443", worker);
        Assert.Contains("      Gateway__CertificateAuthorityPath: /etc/odc/ca.crt", worker);
        Assert.Contains("      gateway: { condition: service_started }", worker);

        // The web process only offers the link to the bot.
        Assert.DoesNotContain("Gateway__", web, StringComparison.Ordinal);
        Assert.Contains("Notifications__Telegram__BotId: ", web, StringComparison.Ordinal);

        // One client, one network with it, buttons to this site alone.
        Assert.Equal(["      Tls__AllowedClients__0: odc-worker"], gateway.Where(static line => line.Contains("AllowedClients", StringComparison.Ordinal)));
        Assert.Equal(["gateway", "worker"], Networks.Where(static service => service.Value.Contains("gate", StringComparer.Ordinal)).Select(static service => service.Key).Order(StringComparer.Ordinal));
        Assert.Contains("      Telegram__LinkHosts__0: ${ODC_HOST:?name the site in .env}", gateway);
        Assert.Contains("leaf gateway \"$cabinet\" gateway serverAuth DNS:gateway\n", Read("stack-setup.sh"), StringComparison.Ordinal);
    }

    [Fact]
    public void Every_state_has_the_file_of_the_token_and_an_earlier_one_moves()
    {
        var setup = Read("stack-setup.sh");

        // Both ways out of the script make it: a new state and one that exists.
        Assert.Equal(2, Lines("stack-setup.sh").Count(static line => line.Trim() == "telegram_token"));
        Assert.Contains("  telegram_token: { file: \"${ODC_STATE:-./state}/secrets/gateway/telegram_token\" }", Lines(Main));
        Assert.Contains("    former=secrets/worker/Notifications__Telegram__BotToken\n", setup, StringComparison.Ordinal);
        Assert.Contains("        mv \"$work/telegram_token\" secrets/gateway/telegram_token\n", setup, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_authentication_server_holds_the_key_that_signs_access_tokens()
    {
        var services = Services(Main);

        Assert.Equal(["auth"], services.Where(static service => Settings(service.Value).Contains("jwt_signing_key", StringComparison.Ordinal)).Select(static service => service.Key));
        Assert.Contains("  jwt_signing_key: { file: \"${ODC_STATE:-./state}/secrets/auth/jwt-signing-key.pem\" }", Lines(Main));
        Assert.Contains("      Authentication__Jwt__SigningKeyPath: /etc/odc/jwt-signing-key.pem", services["auth"]);

        // The web process verifies the tokens with the public half, which the setup script makes of the key.
        Assert.DoesNotContain("SigningKeyPath", Settings(services["web"]), StringComparison.Ordinal);
        Assert.Contains("      - source: jwt_public_key", services["web"]);
        Assert.Contains("      Authentication__Jwt__VerificationKeyPaths__0: /etc/odc/jwt-public-key.pem", services["web"]);
        Assert.Contains("  jwt_public_key: { file: \"${ODC_STATE:-./state}/tls/jwt-public-key.pem\" }", Lines(Main));
        Assert.Contains("openssl pkey -in secrets/auth/jwt-signing-key.pem -pubout ", Read("stack-setup.sh"), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_web_process_reaches_the_back_channel_of_the_authentication_server()
    {
        var services = Services(Main);

        Assert.Equal(
            ["auth", "web"],
            Networks.Where(static service => service.Value.Contains("auth-link", StringComparer.Ordinal)).Select(static service => service.Key).Order(StringComparer.Ordinal));
        Assert.Contains("      Authentication__Server__Listen: ${ODC_AUTH_NETWORK:-172.30.96}.30:8444", services["auth"]);
        Assert.Contains("        ipv4_address: ${ODC_AUTH_NETWORK:-172.30.96}.30", services["auth"]);
        Assert.Equal(
            ["      Authentication__Server__AllowedClients__0: odc-web"],
            services["auth"].Where(static line => line.Contains("AllowedClients", StringComparison.Ordinal)));
        Assert.Contains("      Authentication__Server__Url: https://auth:8444", services["web"]);

        // Both stand in several networks together, and the name alone may lead to another one than the listener's.
        Assert.Contains("      - \"auth:${ODC_AUTH_NETWORK:-172.30.96}.30\"", services["web"]);
        Assert.Contains("      auth: { condition: service_healthy }", services["web"]);

        // The filter of host names holds on that port too, and the web process calls it "auth".
        Assert.Contains("      AllowedHosts: ${ODC_HOST:?name the site in .env};auth", services["auth"]);
        Assert.Contains("leaf auth \"$cabinet\" auth serverAuth DNS:auth\n", Read("stack-setup.sh"), StringComparison.Ordinal);
        Assert.All(["auth", "web"], name => Assert.Contains("      Authentication__Server__CertificateAuthorityPath: /etc/odc/ca.crt", services[name]));
    }

    [Fact]
    public void Every_way_out_has_a_rule_of_the_firewall()
    {
        var script = Read("stack-egress.sh");
        var ways = Networks.Values.SelectMany(static names => names).Where(static name => name.StartsWith("egress-", StringComparison.Ordinal)).ToList();

        Assert.Contains("egress-auth", ways);
        Assert.Contains("auth_ports=\"$(setting ODC_EGRESS_AUTH_PORTS)\"\nauth_ports=\"${auth_ports:-443,636,8443}\"\n", script, StringComparison.Ordinal);

        // The ways out with ports are named one by one; whatever else is not internal — the proxy's network, a network that
        // only publishes a port, a companion's — is found by the project's label and lets nothing leave its bridge
        // (security test of 2026-12-28, W4A-06: "edge" and "egress-forward" had no rule, and without address translation a
        // packet of theirs still left the machine).
        string[] withPorts = ["egress-auth", "egress-web", "egress-worker", "egress-gateway", "egress-av"];
        Assert.All(withPorts, way => Assert.Contains($"allow {way} \"$", script, StringComparison.Ordinal));
        Assert.All(ways.Except(withPorts), way => Assert.DoesNotContain($"allow {way} ", script, StringComparison.Ordinal));
        Assert.Contains("\"${project}_egress-auth\" | \"${project}_egress-web\" | \"${project}_egress-worker\" | \"${project}_egress-gateway\" | \"${project}_egress-av\") return 0 ;;", script, StringComparison.Ordinal);
        Assert.Contains("        if has_ports \"$network\" || is_internal \"$network\"; then\n            continue\n", script.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("iptables -w -A \"$into\" -i \"$bridge\" ! -o \"$bridge\" -j REJECT --reject-with icmp-admin-prohibited", script, StringComparison.Ordinal);
        Assert.Contains("docker network inspect --format '{{.Internal}}' \"$1\"", script, StringComparison.Ordinal);

        // The check asks every network that is not internal, not a list of names.
        var check = script[script.IndexOf("check() {", StringComparison.Ordinal)..script.IndexOf("allow() {", StringComparison.Ordinal)];
        Assert.Contains("if is_internal \"$network\"; then", check, StringComparison.Ordinal);
        Assert.Contains("grep -q -e \"-i $bridge -j REJECT\" -e \"-i $bridge ! -o $bridge -j REJECT\"", check, StringComparison.Ordinal);
    }

    [Fact]
    public void The_firewall_knows_the_settings_of_the_stack_however_it_is_run()
    {
        // Review round 14 (R8-E05): the unit of systemd read .env and the script did not, so an "apply" by hand took the
        // exceptions of the operator away and the check said that all was well.
        var script = Read("stack-egress.sh");
        string[] names = ["COMPOSE_PROJECT_NAME", "ODC_EGRESS_AUTH_PORTS", "ODC_EGRESS_WEB_PORTS", "ODC_EGRESS_WORKER_PORTS", "ODC_EGRESS_GATEWAY_PORTS", "ODC_EGRESS_AV_PORTS", "ODC_EGRESS_PRIVATE"];

        Assert.Contains("\"$here/.env\"", script, StringComparison.Ordinal);
        Assert.All(names, name => Assert.Contains($"=\"$(setting {name})\"\n", script, StringComparison.Ordinal));
        Assert.All(names, name => Assert.DoesNotContain($"${{{name}", script, StringComparison.Ordinal));
        Assert.All(names.Skip(1), static name => Assert.Contains(Lines("env.example"), line => line.StartsWith($"# {name}=", StringComparison.Ordinal)));

        // The check compares what is in force with the same settings.
        var check = script[script.IndexOf("check() {", StringComparison.Ordinal)..script.IndexOf("allow() {", StringComparison.Ordinal)];
        Assert.All(
            ["egress-auth \"$auth_ports\"", "egress-web \"$web_ports\"", "egress-worker \"$worker_ports\"", "egress-gateway \"$gateway_ports\"", "egress-av \"$av_ports\""],
            way => Assert.Contains($"! as_set {way}", check, StringComparison.Ordinal));
    }

    [Fact]
    public void The_wizard_writes_what_the_sample_names_and_no_secret()
    {
        // install.sh does by itself what the guide lists by hand: every setting it puts into .env is one env.example
        // explains, and every file it adds to COMPOSE_FILE is there.
        var wizard = Read("install.sh");
        var sample = Lines("env.example");
        var settings = WizardSetting().Matches(wizard).Select(static match => match.Groups[1].Value).ToList();
        var files = WizardFile().Matches(wizard).Select(static match => $"compose.{match.Groups[1].Value}.yaml").Append("compose.small.yaml").ToList();

        Assert.Contains("ODC_HOST", settings);
        Assert.Contains("COMPOSE_FILE", settings);
        Assert.All(settings, name => Assert.Contains(sample, line => line.StartsWith($"{name}=", StringComparison.Ordinal) || line.StartsWith($"# {name}=", StringComparison.Ordinal)));
        Assert.Equal(["compose.scan.yaml", "compose.gateway.yaml", "compose.logs.yaml", "compose.small.yaml"], files);
        Assert.All(files, file => Assert.Contains(file, Production));
        Assert.Contains("files=\"$files:compose.$1.yaml\"\n", wizard, StringComparison.Ordinal);
        Assert.Contains("files=\"$files:compose.small.yaml\"\n", wizard, StringComparison.Ordinal);

        // The two secrets of the operator go from the keyboard or a file into their files of the state through the standard
        // input of a container: never into .env, onto a command line or into what the wizard prints.
        Assert.Contains("printf '%s' \"$2\" | docker compose run --rm -T --entrypoint /bin/sh setup -c '", wizard, StringComparison.Ordinal);
        Assert.Contains("write_secret secrets/worker/Email__Password \"$mail_password\"\n", wizard, StringComparison.Ordinal);
        Assert.Contains("write_secret secrets/gateway/telegram_token \"$token\"\n", wizard, StringComparison.Ordinal);
        Assert.Contains("chmod 0400 \"$file.new\"\n", wizard, StringComparison.Ordinal);
        Assert.Contains("stty -echo\n", wizard, StringComparison.Ordinal);
        string[] secrets = ["$mail_password", "$token", "$secret", "${token", "${mail_password", "${secret"];
        var told = wizard.Split('\n').Select(static line => line.Trim()).Where(static line => line.StartsWith("say ", StringComparison.Ordinal) || line.StartsWith("echo ", StringComparison.Ordinal) || line.StartsWith("printf '%s=", StringComparison.Ordinal));
        Assert.All(told, line => Assert.All(secrets, secret => Assert.DoesNotContain(secret, line, StringComparison.Ordinal)));

        // What exists is kept: the former .env beside the new one, and the keys by stack-setup.sh, which the wizard only runs.
        Assert.Contains("cp -p .env \"$kept\"\n", wizard, StringComparison.Ordinal);
        Assert.Contains("docker compose run --rm setup < /dev/null\n", wizard, StringComparison.Ordinal);
        Assert.DoesNotContain("openssl", wizard, StringComparison.Ordinal);
        Assert.DoesNotContain("rm -rf", wizard, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repeat_of_the_wizard_keeps_what_the_operator_wrote_into_env()
    {
        // Review R17-01: a second run moved the site to 127.0.0.1, added the small layout by the machine's memory and dropped
        // the operator's own file of Compose and every line env.example does not name. Review R17-05: it took a bot's name
        // and a token the services refuse, and asked its first question for ever once the input had ended.
        Assert.SkipUnless(OperatingSystem.IsLinux() && RuntimeInformation.OSArchitecture == Architecture.X64, "The wizard is a script of sh that checks the machine: it runs where the stack does, Linux on x86-64.");
        using var folder = new TemporaryFolder();
        var stack = Path.Combine(folder.Path, "stack");
        var tools = Path.Combine(folder.Path, "bin");
        Directory.CreateDirectory(stack);
        Directory.CreateDirectory(tools);
        foreach (var file in (string[])["install.sh", "env.example", "compose.yaml", "stack-setup.sh"])
        {
            File.Copy(Path.Combine(ServerAssemblies.RepositoryRoot(), "deploy", "stack", file), Path.Combine(stack, file));
        }

        // Docker is a stub that answers the versions and swallows the rest: nothing is built or started.
        var docker = Path.Combine(tools, "docker");
        await File.WriteAllTextAsync(
            docker,
            "#!/bin/sh\ncase \"$*\" in\n    \"version --format\"*) echo 28.5.0 ;;\n    \"compose version --short\") echo 2.40.0 ;;\n    \"info --format\"*) echo / ;;\n    \"compose ps\"*) echo running ;;\n    *) cat > /dev/null ;;\nesac\n",
            TestContext.Current.CancellationToken);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(docker, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var state = Path.Combine(folder.Path, "state");
        var env = Path.Combine(stack, ".env");
        var sample = (await File.ReadAllLinesAsync(Path.Combine(stack, "env.example"), TestContext.Current.CancellationToken))
            .Select(static line => line switch
            {
                _ when line.StartsWith("ODC_HOST=", StringComparison.Ordinal) => "ODC_HOST=cabinet.test.ua",
                _ when line.StartsWith("ODC_ADMIN_EMAIL=", StringComparison.Ordinal) => "ODC_ADMIN_EMAIL=a@test.ua",
                _ when line.StartsWith("ODC_BIND=", StringComparison.Ordinal) => "ODC_BIND=10.20.30.40",
                _ when line.StartsWith("COMPOSE_FILE=", StringComparison.Ordinal) => "COMPOSE_FILE=compose.yaml:compose.site.yaml:compose.logs.yaml",
                _ when line.StartsWith("COMPOSE_PROFILES=", StringComparison.Ordinal) => "COMPOSE_PROFILES=site,logs",
                _ => line,
            })
            .Concat([$"ODC_STATE={state}", "# The registry of the organization.", "ODC_IMAGE=registry.test.ua/odc:1.2"]);
        await File.WriteAllLinesAsync(env, sample, TestContext.Current.CancellationToken);

        var first = await RunWizardAsync(stack, tools, "--yes --no-start", string.Empty);
        var written = await File.ReadAllLinesAsync(env, TestContext.Current.CancellationToken);

        Assert.True(first.Code == 0, first.Output);
        Assert.Contains("ODC_BIND=10.20.30.40", written);
        Assert.Contains("COMPOSE_FILE=compose.yaml:compose.site.yaml:compose.logs.yaml", written);
        Assert.Contains("COMPOSE_PROFILES=site,logs", written);
        Assert.Contains("ODC_IMAGE=registry.test.ua/odc:1.2", written);
        Assert.Equal("# The registry of the organization.", written[Array.IndexOf(written, "ODC_IMAGE=registry.test.ua/odc:1.2") - 1]);
        Assert.Contains("What changes in .env", first.Output, StringComparison.Ordinal);

        // A second run finds nothing to change, so the operator's own lines are not written twice.
        var second = await RunWizardAsync(stack, tools, "--yes --no-start", string.Empty);
        Assert.True(second.Code == 0, second.Output);
        Assert.Contains("The answers are those .env holds already.", second.Output, StringComparison.Ordinal);
        Assert.Equal(written, await File.ReadAllLinesAsync(env, TestContext.Current.CancellationToken));

        // Answers of the keyboard: the logs off and the malware scan on. The stack's own files change, the operator's stays
        // where it stood; every changed line is shown first.
        var answers = string.Join('\n', string.Empty, string.Empty, string.Empty, string.Empty, "no", "yes", "no", "no", string.Empty, string.Empty, "no", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        var third = await RunWizardAsync(stack, tools, "--no-start", answers);
        Assert.True(third.Code == 0, third.Output);
        Assert.Contains("COMPOSE_FILE=compose.yaml:compose.scan.yaml:compose.site.yaml", await File.ReadAllLinesAsync(env, TestContext.Current.CancellationToken));
        Assert.Contains("COMPOSE_PROFILES=scan,site", await File.ReadAllLinesAsync(env, TestContext.Current.CancellationToken));
        Assert.Contains("  - COMPOSE_FILE=compose.yaml:compose.site.yaml:compose.logs.yaml", third.Output, StringComparison.Ordinal);

        // An input that ends is no answer.
        var closed = await RunWizardAsync(stack, tools, "--no-start", string.Empty);
        Assert.Equal(2, closed.Code);
        Assert.Contains("The input ended before every question was answered", closed.Output, StringComparison.Ordinal);

        // What the gateway and the cabinet refuse at their start is refused here, and nothing is written.
        var before = await File.ReadAllTextAsync(env, TestContext.Current.CancellationToken);
        var token = Path.Combine(folder.Path, "token");
        await File.WriteAllTextAsync(token, "12345:abc", TestContext.Current.CancellationToken);
        var telegram = string.Join('\n', string.Empty, string.Empty, string.Empty, string.Empty, "no", "no", "no", "no", string.Empty, "no", "yes", "my_cabinet_bot", string.Empty, string.Empty);
        var shortToken = await RunWizardAsync(stack, tools, $"--no-start --telegram-token-file {token}", telegram);
        Assert.Equal(2, shortToken.Code);
        Assert.Contains("That is no token of @BotFather", shortToken.Output, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllTextAsync(env, TestContext.Current.CancellationToken));

        await File.WriteAllTextAsync(env, before.Replace("ODC_TELEGRAM_BOT=", "ODC_TELEGRAM_BOT=my-bot.ua", StringComparison.Ordinal).Replace("COMPOSE_FILE=compose.yaml:", "COMPOSE_FILE=compose.yaml:compose.gateway.yaml:", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var oddName = await RunWizardAsync(stack, tools, "--yes --no-start", string.Empty);
        Assert.Equal(2, oddName.Code);
        Assert.Contains("5 to 32 Latin letters, digits and _", oddName.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_machine_itself_is_closed_to_every_network_of_the_stack()
    {
        // Security test S11-01: only the ways out were closed, so a container of an internal network or of the proxy's
        // still reached whatever the machine listens with on every address, at the gateway of its own network.
        var script = Read("stack-egress.sh");

        Assert.Contains("docker network ls --filter \"label=com.docker.compose.project=$project\" --format '{{.Name}}'", script, StringComparison.Ordinal);
        Assert.Contains("iptables -w -A \"$into_host\" -i \"$bridge\" -m conntrack --ctstate NEW -j REJECT --reject-with icmp-admin-prohibited", script, StringComparison.Ordinal);

        // Applied once for all the networks, after the rules of the ways out, and never per way out alone.
        var apply = script[script.IndexOf("    apply)", StringComparison.Ordinal)..script.IndexOf("    remove)", StringComparison.Ordinal)];
        Assert.Contains("        close_host\n", apply, StringComparison.Ordinal);
        var allow = script[script.IndexOf("allow() {", StringComparison.Ordinal)..script.IndexOf("case \"${1:-}\" in", StringComparison.Ordinal)];
        Assert.DoesNotContain("$host_chain", allow, StringComparison.Ordinal);
        Assert.DoesNotContain("$into_host", allow, StringComparison.Ordinal);
    }

    [Fact]
    public void The_rules_of_the_firewall_are_replaced_in_one_step_and_can_be_asked_for()
    {
        // The review of 2026-12-28 (R2): "apply" took the old rules away before it wrote the new ones, nothing applied
        // them after a reboot and nothing told that they were missing.
        var script = Read("stack-egress.sh").ReplaceLineEndings("\n");
        var apply = script[script.IndexOf("    apply)", StringComparison.Ordinal)..script.IndexOf("    check)", StringComparison.Ordinal)];

        // The new chains are filled and put before the old ones, which go only then.
        var steps = new[]
        {
            "        settle DOCKER-USER \"$chain\"\n",
            "        settle INPUT \"$host_chain\"\n",
            "        into=\"$chain-NEW\"\n",
            "        iptables -w -N \"$into\"\n",
            "        close_others\n",
            "        close_host\n",
            "        iptables -w -I DOCKER-USER 1 -j \"$into\"\n",
            "        iptables -w -I INPUT 1 -j \"$into_host\"\n",
            "        drop \"$chain\" \"$host_chain\"\n",
            "        iptables -w -E \"$into\" \"$chain\"\n",
            "        iptables -w -E \"$into_host\" \"$host_chain\"\n",
        };
        var places = steps.Select(step => apply.IndexOf(step, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, places);
        Assert.Equal(places.Order(), places);
        Assert.DoesNotContain("        remove\n", apply, StringComparison.Ordinal);

        // An "apply" cut off at one of its last steps left its new chains in force under their temporary names, and the
        // next one took them away before it built anything: everything was open meanwhile (security test of 2026-12-28,
        // W4A-03). Now it finishes what that run put in force, and takes away only a new chain nothing leads to.
        Assert.DoesNotContain("drop \"$into\"", apply, StringComparison.Ordinal);
        var settle = script[script.IndexOf("settle() {", StringComparison.Ordinal)..script.IndexOf("drop() {", StringComparison.Ordinal)];
        var finishing = new[]
        {
            "    if iptables -w -C \"$1\" -j \"$2-NEW\" 2>/dev/null; then\n",
            "        iptables -w -X \"$2\" 2>/dev/null || true\n",
            "        iptables -w -E \"$2-NEW\" \"$2\"\n",
            "    else\n",
            "        iptables -w -X \"$2-NEW\" 2>/dev/null || true\n",
        };
        var order = finishing.Select(step => settle.IndexOf(step, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);

        // A rule somebody put before the stack's decides first, so the check asks for the first place and not only for
        // the jump (W4A-07: a foreign ACCEPT stood before the rules and the check said they were in force).
        Assert.Contains("    [ \"$(iptables -w -S \"$1\" 1 2>/dev/null)\" = \"-A $1 -j $2\" ]\n", script, StringComparison.Ordinal);
        Assert.Contains("    leads DOCKER-USER \"$chain\" || {", script, StringComparison.Ordinal);
        Assert.Contains("    leads INPUT \"$host_chain\" || {", script, StringComparison.Ordinal);

        Assert.Contains("iptables -w -C DOCKER-USER -j \"$chain\"", script, StringComparison.Ordinal);
        Assert.Contains("iptables -w -C INPUT -j \"$host_chain\"", script, StringComparison.Ordinal);
        Assert.Contains("Usage: stack-egress.sh apply|show|check|remove", script, StringComparison.Ordinal);

        var unit = Read("odc-stack-egress.service").ReplaceLineEndings("\n");
        Assert.Contains("After=docker.service\n", unit, StringComparison.Ordinal);
        Assert.Contains("PartOf=docker.service\n", unit, StringComparison.Ordinal);
        Assert.Contains("Type=oneshot\nRemainAfterExit=yes\n", unit, StringComparison.Ordinal);
        Assert.Contains("stack-egress.sh apply\n", unit, StringComparison.Ordinal);
        Assert.DoesNotContain("ExecStop", unit.Split('\n').Where(static line => !line.StartsWith('#')).Aggregate(string.Empty, static (all, line) => all + line + "\n"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Main)]
    [InlineData("compose.logs.yaml")]
    [InlineData(Gateway)]
    [InlineData("compose.scan.yaml")]
    [InlineData("compose.small.yaml")]
    [InlineData("compose.companions.yaml")]
    public void No_network_of_the_stack_has_addresses_the_firewall_does_not_cover(string file)
    {
        // The rules are of iptables alone, so a network with IPv6 would have a way out nothing closes.
        Assert.DoesNotContain("enable_ipv6", Read(file), StringComparison.Ordinal);
    }

    [Fact]
    public void A_state_made_before_the_authentication_server_is_changed_only_when_it_is_asked_for()
    {
        var setup = Read("stack-setup.sh");

        // Without the word the script stops and names the steps; with it the key moves, so nobody is signed out.
        Assert.Contains("if [ \"${ODC_ADD_AUTH:-}\" != yes ]; then", setup, StringComparison.Ordinal);
        Assert.Contains("cp secrets/web/jwt-signing-key.pem \"$more/auth/jwt-signing-key.pem\"", setup, StringComparison.Ordinal);
        Assert.Contains("rm -f secrets/web/jwt-signing-key.pem", setup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_processes_have_their_roles_and_ways_of_delivery()
    {
        var services = Services(Main);
        var shared = Block(Lines(Main), "x-odc-environment: &odc-environment");

        Assert.Contains("      Hosting__Role: Auth", services["auth"]);
        Assert.Contains("      Outbox__Delivery: Broker", services["auth"]);
        Assert.Contains("      Broker__UserName: odc_auth", services["auth"]);
        Assert.Contains("      Hosting__Role: Web", services["web"]);
        Assert.Contains("      Outbox__Delivery: Broker", services["web"]);
        Assert.Contains("      Broker__UserName: odc_web", services["web"]);
        Assert.Contains("      Hosting__Role: Worker", services["worker"]);
        Assert.Contains("      Outbox__Delivery: Inline", services["worker"]);
        Assert.Contains("      Broker__UserName: odc_worker", services["worker"]);
        Assert.Contains("  Organizations__Servers: \"1\"", shared);
        Assert.Contains("  Organizations__AuthServers: \"1\"", shared);
        Assert.Contains("  Organizations__Processes: \"3\"", shared);
        Assert.Contains("  Seed__DemoData: \"false\"", shared);

        // The cabinet comes back after a restart of the machine: "on-failure" leaves a process that was stopped well down.
        Assert.Contains("  restart: unless-stopped", Block(Lines(Main), "x-odc-process: &odc-process"));
        Assert.Contains("  Organizations__BackupRootShared: \"true\"", shared);
        Assert.All(["auth", "web", "worker"], name => Assert.Contains("    <<: [*hardening, *odc-image, *odc-process]", services[name]));
        Assert.All(["auth", "web", "worker"], name => Assert.DoesNotContain(services[name], static line => line.StartsWith("    restart:", StringComparison.Ordinal)));
        Assert.Contains("    depends_on: &odc-dependencies", services["auth"]);
        Assert.Contains("      migrate: { condition: service_completed_successfully }", services["auth"]);
        Assert.All(["web", "worker"], name => Assert.Contains("      <<: *odc-dependencies", services[name]));
    }

    [Fact]
    public void Requests_reach_the_processes_only_through_the_proxy()
    {
        var services = Services(Main);

        // Both stand in the networks of the servers it calls. Listening on every address it took requests
        // from each of them, past the proxy and its limits (the test of the stack, 2026-12-26).
        Assert.Contains("      ASPNETCORE_HTTP_PORTS: \"\"", services["web"]);
        Assert.Contains("      ASPNETCORE_URLS: http://127.0.0.1:8080;http://${ODC_EDGE_NETWORK:-172.30.97}.20:8080", services["web"]);
        Assert.Contains("        ipv4_address: ${ODC_EDGE_NETWORK:-172.30.97}.20", services["web"]);
        Assert.Contains("      ReverseProxy__KnownProxies__0: ${ODC_EDGE_NETWORK:-172.30.97}.10", services["web"]);
        Assert.Contains("        ipv4_address: ${ODC_EDGE_NETWORK:-172.30.97}.10", services["proxy"]);

        Assert.Contains("      ASPNETCORE_HTTP_PORTS: \"\"", services["auth"]);
        Assert.Contains("      ASPNETCORE_URLS: http://127.0.0.1:8080;http://${ODC_EDGE_NETWORK:-172.30.97}.30:8080", services["auth"]);
        Assert.Contains("        ipv4_address: ${ODC_EDGE_NETWORK:-172.30.97}.30", services["auth"]);
        Assert.Contains("      ReverseProxy__KnownProxies__0: ${ODC_EDGE_NETWORK:-172.30.97}.10", services["auth"]);

        // The proxy is given those two addresses and no name: a name Docker's DNS server did not know yet was answered
        // by the resolver of the machine, and requests went to an address of the internet (the same test). The script
        // itself is read in ContainerSamplesTests, with the trial's.
        Assert.Contains("      ODC_WEB_ADDRESS: ${ODC_EDGE_NETWORK:-172.30.97}.20", services["proxy"]);
        Assert.Contains("      ODC_AUTH_ADDRESS: ${ODC_EDGE_NETWORK:-172.30.97}.30", services["proxy"]);
        Assert.Contains("          ip_range: ${ODC_EDGE_NETWORK:-172.30.97}.128/25", Lines(Main));
        Assert.DoesNotContain(services["proxy"], static line => line.TrimStart().StartsWith("extra_hosts:", StringComparison.Ordinal));

        // The worker answers nothing but its own health check.
        Assert.Contains("      ASPNETCORE_HTTP_PORTS: \"\"", services["worker"]);
        Assert.Contains("      ASPNETCORE_URLS: http://127.0.0.1:8081", services["worker"]);
    }

    [Fact]
    public void The_proxy_has_the_page_of_the_maintenance_and_only_reads_its_switch()
    {
        var proxy = Services(Main)["proxy"];

        // Where deploy/nginx/odc.conf looks for both (ContainerSamplesTests).
        Assert.Contains("        target: /etc/nginx/odc/maintenance.html", proxy);
        Assert.Contains("  proxy_maintenance_page: { file: ../nginx/maintenance.html }", Section(Main, "configs"));
        var folder = proxy.IndexOf("        source: ${ODC_STATE:-./state}/maintenance");
        Assert.True(folder > 0, "The folder of the switch is not mounted.");
        Assert.Equal("        target: /etc/nginx/odc-switch", proxy[folder + 1]);
        Assert.Equal("        read_only: true", proxy[folder + 2]);

        // Every run of the setup makes the folder, also in a state made before it.
        Assert.Contains("mkdir -p ca tls maintenance", Lines("stack-setup.sh"));
        Assert.Contains("chmod 0755 . ca tls maintenance", Lines("stack-setup.sh"));
    }

    [Fact]
    public void The_proxy_keeps_the_bodies_under_way_out_of_its_memory()
    {
        // Review round 14 (R8-E01): nginx takes a body whole before it asks the cabinet, so a few uploads of 50 MB by
        // anybody at once ended the container.
        var proxy = Services(Main)["proxy"];

        Assert.DoesNotContain(
            Services(Main)["proxy"].Concat(Services("compose.small.yaml")["proxy"]).Concat(Services("compose.logs.yaml")["proxy"]),
            static line => line.StartsWith("    tmpfs:", StringComparison.Ordinal) && line.Contains("/var/cache/nginx", StringComparison.Ordinal));
        Assert.Contains("      - proxy-cache:/var/cache/nginx", proxy);
        Assert.Contains("  proxy-cache:", Section(Main, "volumes"));
    }

    [Theory]
    [InlineData("deploy/stack/stack-setup.sh", "rm -rf \"$PWD\"/.new.*")]
    [InlineData("deploy/container/trial-setup.sh", "rm -rf /work/.trial-new.*")]
    public void A_setup_that_was_cut_off_leaves_no_keys_behind(string script, string clean)
    {
        // Review round 14 (R8-E08): the working folder of a run that was stopped kept private keys and passwords.
        var lines = File.ReadAllLines(Path.Combine(ServerAssemblies.RepositoryRoot(), script)).ToList();
        var made = lines.FindIndex(static line => line.StartsWith("work=\"$(mktemp -d ", StringComparison.Ordinal));

        Assert.InRange(lines.IndexOf(clean), 0, made);
        Assert.All(
            ["trap 'if [ -n \"$work\" ]; then rm -rf \"$work\"; fi' EXIT", "trap 'exit 130' INT", "trap 'exit 143' TERM", "trap 'exit 129' HUP"],
            trap => Assert.InRange(lines.IndexOf(trap), 0, made));
    }

    [Fact]
    public void Only_the_web_process_and_the_worker_may_ask_the_processing_service()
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

        // By its fixed address: Docker's DNS server passes the name of a stopped container to the resolver of the machine,
        // and the files go without encryption (review round 14, R8-E02).
        Assert.Contains("      Storage__Antivirus__Host: ${ODC_SCAN_NETWORK:-172.30.95}.30", Services("compose.scan.yaml")["web"]);
        Assert.Contains("        ipv4_address: ${ODC_SCAN_NETWORK:-172.30.95}.30", Services(Main)["clamd"]);
        Assert.Contains("          ip_range: ${ODC_SCAN_NETWORK:-172.30.95}.128/25", Block(Section(Main, "networks"), "  scan:"));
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
    [InlineData(Gateway)]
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

        var auth = """
                  "user": "odc_auth", "vhost": "odc",
                  "configure": "^odc\\\\.signals\\\\..*\$",
                  "write": "^(odc\\\\.outbox|odc\\\\.signals(\\\\..*)?)\$",
                  "read": "^odc\\\\.signals(\\\\..*)?\$"
            """.ReplaceLineEndings("\n");
        Assert.Contains(auth, setup, StringComparison.Ordinal);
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
    /// A line that mounts a key or a token.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("- source: [a-z_]+_(?:key|token|password|backplane)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyOrToken();

    /// <summary>
    /// A setting the wizard writes into <c>.env</c>.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^ {8}([A-Z_]+)\) echo ", RegexOptions.CultureInvariant | RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WizardSetting();

    /// <summary>
    /// A file the wizard adds to those of Compose, with its profile.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\|\| add ([a-z]+)$", RegexOptions.CultureInvariant | RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WizardFile();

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
    /// Runs the wizard in a copy of the stack's folder, with a stub in place of Docker.
    /// </summary>
    /// <param name="stack">The copy.</param>
    /// <param name="tools">The folder of the stub, first on the path.</param>
    /// <param name="arguments">The wizard's arguments.</param>
    /// <param name="input">What the keyboard answers; empty: an input that ends at once.</param>
    /// <returns>The exit code and everything it printed.</returns>
    private static async Task<(int Code, string Output)> RunWizardAsync(string stack, string tools, string arguments, string input)
    {
        using var process = new System.Diagnostics.Process
        {
            StartInfo = new System.Diagnostics.ProcessStartInfo("sh", $"install.sh {arguments}")
            {
                WorkingDirectory = stack,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        process.StartInfo.Environment["PATH"] = $"{tools}:{Environment.GetEnvironmentVariable("PATH")}";
        process.Start();
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await output + await errors);
    }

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
    /// What a container is told, without the comments.
    /// </summary>
    /// <param name="service">The container's lines.</param>
    /// <returns>The text.</returns>
    private static string Settings(List<string> service) => string.Join('\n', service.Where(static line => !IsComment(line)));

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
