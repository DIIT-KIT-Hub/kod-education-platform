using System.Text.Json;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Documents.Import.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Platform.Endpoints;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The image and the compose files of <c>deploy/container</c> (docs/CONTAINERS.md): they run the versions the repository
/// pins, reuse the proxy's sample as it stands and turn no check of the cabinet off. Nothing is built or run here.
/// </summary>
public sealed class ContainerSamplesTests
{
    /// <summary>
    /// The file with which the operator has the proxy answer instead of the cabinet.
    /// </summary>
    private const string MaintenanceSwitch = "/etc/nginx/odc-switch/maintenance.on";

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
        var refusal = sample.IndexOf("    location @odc_too_many_requests {");

        // The problem is a problem whatever was asked for: without the empty list of types a refused picture answered
        // with the type of its extension (security test of 2026-12-28, S1-05).
        Assert.Equal(["        types { }", "        default_type application/problem+json;"], sample.Skip(refusal + 1).Where(static line => !line.TrimStart().StartsWith('#')).Take(2));
        Assert.Contains("        add_header Retry-After 5 always;", sample);

        // The application never sees this answer, so its header of the transport security is named here (RFC 6797 §7.1).
        Assert.Equal(6, sample.Count(static line => line == "        add_header Strict-Transport-Security \"max-age=31536000; includeSubDomains\" always;"));
        Assert.Contains(sample, static line => line.StartsWith("        return 429 '{", StringComparison.Ordinal) && line.Contains("\"code\":\"too_many_requests\"", StringComparison.Ordinal));
    }

    [Fact]
    public void A_body_over_the_proxys_limit_is_refused_as_the_application_refuses_one()
    {
        // Review round 14 (R8-E07): the client got nginx's page in HTML instead of a problem with a code.
        const string Before = "        return 413 '";
        const string After = "';";
        var sample = Lines(Read("deploy/nginx/odc.conf"));
        var answer = LocationOf(sample, "@odc_too_large");
        var returned = Assert.Single(answer, static line => line.StartsWith(Before, StringComparison.Ordinal));
        Assert.EndsWith(After, returned, StringComparison.Ordinal);
        using var problem = JsonDocument.Parse(returned[Before.Length..^After.Length]);

        Assert.Contains("    error_page 413 @odc_too_large;", sample);
        Assert.Contains("        types { }", answer);
        Assert.Contains("        default_type application/problem+json;", answer);
        Assert.Contains("        add_header Cache-Control no-store always;", answer);
        Assert.Contains("        add_header X-Content-Type-Options nosniff always;", answer);
        Assert.Equal(413, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(ApiEndpoints.UnreadableCode, problem.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("detail").GetString()));
    }

    [Theory]
    [InlineData("signing/files", 125)]
    [InlineData("document-imports", 120)]
    public void The_proxy_lets_the_largest_requests_of_the_api_through(string address, int megabytes)
    {
        // Every other address has the 51 MB of the server: at these two nginx refused what the application takes (413).
        var location = LocationOf(Lines(Read("deploy/nginx/odc.conf")), $"~* ^(/o/[^/]+)?/api/v1/{address}/?$");

        Assert.Contains($"        client_max_body_size {megabytes}m;", location);
        Assert.Contains("        proxy_pass http://odc;", location);

        // A location with a header of its own would take none from above.
        Assert.DoesNotContain(location, static line => line.TrimStart().StartsWith("proxy_set_header", StringComparison.Ordinal));
        Assert.Equal(120, new ImportOptions().MaxRequestMegabytes);
        Assert.Equal(125, (2 * new SignedFilesOptions().MaxFilesMegabytes) + 5);
    }

    [Fact]
    public void No_server_of_the_proxy_names_its_version()
    {
        var sample = Lines(Read("deploy/nginx/odc.conf"));

        // Said once, outside every server: the default server, which answers a request for another name than its TLS
        // session asked for, has no place of its own to say it (security test of 2026-12-28, S1-01).
        Assert.Equal(["server_tokens off;"], sample.Where(static line => line.Contains("server_tokens", StringComparison.Ordinal) && !line.TrimStart().StartsWith('#')));
    }

    [Fact]
    public void A_silent_connection_is_given_up_after_the_same_time_whatever_its_name()
    {
        // Security test of 2026-12-28, W4A-08: the wait for the first request of a connection is timed by the default
        // server of its port, which named no time, so the cabinet's 15 s held only from the second request on.
        var sample = Lines(Read("deploy/nginx/odc.conf"));
        var servers = sample
            .Select(static (line, index) => (line, index))
            .Where(static pair => pair.line == "server {")
            .Select(pair => sample.Skip(pair.index + 1).TakeWhile(static line => line != "}").ToList())
            .ToList();
        var defaults = servers.Where(static server => server.Any(static line => line.EndsWith(" default_server;", StringComparison.Ordinal))).ToList();

        Assert.Equal(2, defaults.Count);
        Assert.All(defaults, static server => Assert.Contains("    client_header_timeout 15s;", server));
        Assert.Contains(servers, static server => server.Contains("    http2 on;") && server.Contains("    client_header_timeout 15s;"));
    }

    [Fact]
    public void The_operators_switch_makes_the_proxy_answer_503_by_itself()
    {
        var sample = Lines(Read("deploy/nginx/odc.conf"));
        var condition = sample.IndexOf($"    if (-f {MaintenanceSwitch}) {{");

        Assert.True(condition >= 0, "The switch is not looked for.");
        Assert.Equal("        return 503;", sample[condition + 1]);
        Assert.Contains("    error_page 503 $odc_maintenance;", sample);
        Assert.All(
            ["@odc_maintenance_problem", "@odc_maintenance_page"],
            name =>
            {
                var answer = LocationOf(sample, name);

                // A location with a header of its own takes none from above, so each names them all.
                Assert.Contains("        add_header Retry-After 120 always;", answer);
                Assert.Contains("        add_header Cache-Control no-store always;", answer);
                Assert.Contains("        add_header X-Content-Type-Options nosniff always;", answer);
                Assert.Contains("        add_header Strict-Transport-Security \"max-age=31536000; includeSubDomains\" always;", answer);
                Assert.Contains(answer, static line => line.StartsWith("        add_header Content-Security-Policy \"default-src 'none'; style-src 'unsafe-inline';", StringComparison.Ordinal) && line.EndsWith(" always;", StringComparison.Ordinal));
            });
        Assert.Contains("        root /etc/nginx/odc;", LocationOf(sample, "@odc_maintenance_page"));
        Assert.Contains("        try_files /maintenance.html =503;", LocationOf(sample, "@odc_maintenance_page"));
    }

    [Fact]
    public void The_proxys_maintenance_is_the_problem_the_application_answers_while_it_is_closed()
    {
        const string Before = "        return 503 '";
        const string After = "';";
        var answer = LocationOf(Lines(Read("deploy/nginx/odc.conf")), "@odc_maintenance_problem");
        var returned = Assert.Single(answer, static line => line.StartsWith(Before, StringComparison.Ordinal));
        Assert.EndsWith(After, returned, StringComparison.Ordinal);
        using var problem = JsonDocument.Parse(returned[Before.Length..^After.Length]);

        Assert.Contains("        default_type application/problem+json;", answer);
        Assert.Equal(503, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("maintenance", problem.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("detail").GetString()));

        // The proxy knows neither the mode nor the planned end, and says nothing of them.
        Assert.False(problem.RootElement.TryGetProperty("maintenance", out _));
    }

    [Fact]
    public void An_application_that_does_not_answer_is_a_503_of_the_proxy_with_the_moment_to_try_again()
    {
        // Security test of 2026-12-28, W4A-01: with the web process or the authentication server stopped, starting or
        // silent, nginx answered its own 502 or 504: a page in HTML for a program too, with no moment to try again and
        // none of the headers.
        const string Before = "        return 503 '";
        const string After = "';";
        var sample = Lines(Read("deploy/nginx/odc.conf"));

        Assert.Contains("    error_page 502 504 =503 $odc_unavailable;", sample);

        // A page for a person and the problem for a program, divided exactly as during the maintenance.
        var map = sample.IndexOf("map \"$request_method:$uri\" $odc_unavailable {");
        var maintenance = sample.IndexOf("map \"$request_method:$uri\" $odc_maintenance {");
        Assert.True(map >= 0, "The answers are not told apart.");
        Assert.Equal("    default @odc_unavailable_problem;", sample[map + 1]);
        Assert.Equal(sample[maintenance + 2].Replace("@odc_maintenance_page", "@odc_unavailable_page", StringComparison.Ordinal), sample[map + 2]);

        Assert.All(
            ["@odc_unavailable_problem", "@odc_unavailable_page"],
            name =>
            {
                var answer = LocationOf(sample, name);

                // Longer than the client waits by itself: a request that was sent on may have been carried out.
                Assert.Contains("        add_header Retry-After 15 always;", answer);
                Assert.Contains("        add_header Cache-Control no-store always;", answer);
                Assert.Contains("        add_header X-Content-Type-Options nosniff always;", answer);
                Assert.Contains("        add_header Strict-Transport-Security \"max-age=31536000; includeSubDomains\" always;", answer);
                Assert.Contains(answer, static line => line.StartsWith("        add_header Content-Security-Policy \"default-src 'none'; style-src 'unsafe-inline';", StringComparison.Ordinal) && line.EndsWith(" always;", StringComparison.Ordinal));

                // No type by the address asked for, and nothing read from a file that may be missing.
                Assert.Contains("        types { }", answer);
                Assert.DoesNotContain(answer, static line => line.Contains("try_files", StringComparison.Ordinal) || line.Contains("root ", StringComparison.Ordinal));
                var returned = Assert.Single(answer, static line => line.TrimStart().StartsWith("return ", StringComparison.Ordinal));
                Assert.StartsWith(Before, returned, StringComparison.Ordinal);
                Assert.EndsWith(After, returned, StringComparison.Ordinal);
            });

        var problemAnswer = LocationOf(sample, "@odc_unavailable_problem");
        var text = problemAnswer.Single(static line => line.StartsWith(Before, StringComparison.Ordinal));
        using var problem = JsonDocument.Parse(text[Before.Length..^After.Length]);
        Assert.Contains("        default_type application/problem+json;", problemAnswer);
        Assert.Equal(503, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("unavailable", problem.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("detail").GetString()));

        var pageAnswer = LocationOf(sample, "@odc_unavailable_page");
        var page = pageAnswer.Single(static line => line.StartsWith(Before, StringComparison.Ordinal))[Before.Length..^After.Length];
        Assert.Contains("        default_type text/html;", pageAnswer);
        Assert.Contains("        charset utf-8;", pageAnswer);
        Assert.Contains("<html lang=\"uk\">", page, StringComparison.Ordinal);
        Assert.Contains("<section lang=\"en\">", page, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\">", page, StringComparison.Ordinal);

        // The text stands between apostrophes of nginx, and the page needs nothing but itself.
        Assert.All(
            ["'", "<script", "http://", "https://", "@import", "url(", "src=", "href=", "mailto:"],
            outside => Assert.DoesNotContain(outside, page, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("GET:/", true)]
    [InlineData("HEAD:/o/FUND/documents", true)]
    [InlineData("GET:/verify/ORG-ABCD", true)]
    [InlineData("GET:/apiary", true)]
    [InlineData("POST:/", false)]
    [InlineData("GET:/api/v1/documents", false)]
    [InlineData("GET:/o/FUND/api/v1/live/negotiate", false)]
    [InlineData("GET:/media/0f8fad5b-d9cb-469f-a165-70867728950e", false)]
    [InlineData("GET:/health/ready", false)]
    [InlineData("POST:/csp-reports", false)]
    public void During_the_proxys_maintenance_a_page_gets_the_page_and_a_program_the_problem(string request, bool isPage)
    {
        const string After = "\" @odc_maintenance_page;";
        const string Before = "    \"~*";
        var sample = Lines(Read("deploy/nginx/odc.conf"));
        var map = sample.IndexOf("map \"$request_method:$uri\" $odc_maintenance {");

        Assert.True(map >= 0, "The answers are not told apart.");
        Assert.Equal("    default @odc_maintenance_problem;", sample[map + 1]);
        Assert.StartsWith(Before, sample[map + 2], StringComparison.Ordinal);
        Assert.EndsWith(After, sample[map + 2], StringComparison.Ordinal);
        var pattern = sample[map + 2][Before.Length..^After.Length];
        Assert.Equal(isPage, Regex.IsMatch(request, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void The_page_of_the_maintenance_needs_nothing_but_itself()
    {
        var page = Read("deploy/nginx/maintenance.html");

        Assert.Contains("<html lang=\"uk\">", page, StringComparison.Ordinal);
        Assert.Contains("<section lang=\"en\">", page, StringComparison.Ordinal);
        Assert.Contains("prefers-color-scheme: dark", page, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\">", page, StringComparison.Ordinal);
        Assert.All(
            ["<script", "http://", "https://", "@import", "url(", "src=", "href=", "mailto:"],
            outside => Assert.DoesNotContain(outside, page, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("deploy/nginx/odc.conf")]
    [InlineData("deploy/container/proxy-start.sh")]
    [InlineData("deploy/stack/nginx/proxy-start.sh")]
    [InlineData("deploy/stack/nginx/log-format.conf")]
    public void No_proxy_replaces_an_answer_of_the_application(string file)
        => Assert.DoesNotContain("proxy_intercept_errors on", Read(file), StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void The_trials_proxy_keeps_the_bodies_under_way_on_the_disk()
    {
        // As in the stack (StackSamplesTests; review round 14, R8-E01).
        var trial = Lines(Read("deploy/container/compose.yaml"));

        Assert.Contains("      - proxy-cache:/var/cache/nginx", trial);
        Assert.Contains("  proxy-cache:", trial);
        Assert.DoesNotContain(trial, static line => line.StartsWith("    tmpfs:", StringComparison.Ordinal) && line.Contains("/var/cache/nginx", StringComparison.Ordinal));
    }

    [Fact]
    public void The_trials_proxy_has_the_page_of_the_maintenance_and_only_reads_its_switch()
    {
        var trial = Lines(Read("deploy/container/compose.yaml"));

        Assert.All(
            [("../nginx/maintenance.html", "/etc/nginx/odc/maintenance.html"), ("./trial/maintenance", "/etc/nginx/odc-switch")],
            mount =>
            {
                var source = trial.IndexOf($"        source: {mount.Item1}");
                Assert.True(source >= 0, $"{mount.Item1} is not mounted.");
                Assert.Equal($"        target: {mount.Item2}", trial[source + 1]);
                Assert.Equal("        read_only: true", trial[source + 2]);
            });
        Assert.Contains("mkdir -p trial/maintenance", Lines(Read("deploy/container/trial-setup.sh")));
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

    [Fact]
    public void The_proxy_takes_only_a_few_large_bodies_of_one_client_at_once_r4_f01()
    {
        // Review R4-F01: nginx keeps a body on the disk before anybody signed in, 300 of 120 MB from one address.
        var sample = Lines(Read("deploy/nginx/odc.conf"));

        Assert.Contains(sample, static line => line.StartsWith("limit_conn_zone $odc_large ", StringComparison.Ordinal));
        Assert.Contains(sample, static line => line.StartsWith("    limit_conn odc_large ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("POST:10000000:", true)]
    [InlineData("PUT:125829120:", true)]
    [InlineData("POST:9999999:", false)]
    [InlineData("POST::", true)]
    [InlineData("POST::chunked", true)]
    [InlineData("GET::", false)]
    [InlineData("DELETE::", false)]
    [InlineData("DELETE::chunked", true)]
    [InlineData("DELETE:10000000:", true)]
    public void A_request_that_usually_has_no_body_is_no_large_one_r16_02(string request, bool isLarge)
    {
        // The browser deletes without a body: while ten uploads of an office ran, nobody there could delete a draft.
        var patterns = Lines(Read("deploy/nginx/odc.conf"))
            .SkipWhile(static line => !line.EndsWith(" $odc_large {", StringComparison.Ordinal))
            .Skip(1)
            .TakeWhile(static line => line != "}")
            .Select(static line => line.Trim())
            .Where(static line => line.StartsWith("\"~", StringComparison.Ordinal))
            .Select(static line => line[2..line.LastIndexOf('"')])
            .ToList();

        Assert.Equal(3, patterns.Count);
        Assert.Equal(isLarge, patterns.Exists(pattern => Regex.IsMatch(request, pattern, RegexOptions.None, TimeSpan.FromSeconds(1))));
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
    /// What stands in a named location of the proxy's sample.
    /// </summary>
    /// <param name="sample">The lines of the sample.</param>
    /// <param name="name">The name of the location.</param>
    /// <returns>The lines between its brackets.</returns>
    private static List<string> LocationOf(List<string> sample, string name)
    {
        var start = sample.IndexOf($"    location {name} {{");
        Assert.True(start >= 0, $"There is no location {name}.");
        return [.. sample.Skip(start + 1).TakeWhile(static line => line != "    }")];
    }

    /// <summary>
    /// The lines of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The lines, without their ends.</returns>
    private static List<string> Lines(string text) => [.. text.ReplaceLineEndings("\n").Split('\n')];
}
