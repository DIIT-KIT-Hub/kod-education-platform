using System.Text.Json;
using System.Text.RegularExpressions;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The way of the logs to OpenSearch in the stack (<c>deploy/stack</c>): what Fluent Bit may read, who may do what in the
/// log store, and how long it keeps the logs. The files are read as text: nothing here starts a container.
/// </summary>
public sealed partial class LogStackSamplesTests
{
    /// <summary>
    /// The files Fluent Bit may read: the cabinet's own JSON logs. Never the audit trail, PostgreSQL's or nginx's.
    /// </summary>
    private static readonly string[] ReadFiles =
    [
        "/var/log/odc/auth/*.log",
        "/var/log/odc/gateway/*.log",
        "/var/log/odc/processing/*.log",
        "/var/log/odc/validation/*.log",
        "/var/log/odc/web/*.log",
        "/var/log/odc/worker/*.log",
    ];

    [Fact]
    public void Fluent_Bit_reads_only_the_files_of_the_cabinet()
    {
        var configuration = Settings("fluent-bit", "fluent-bit.yaml");

        Assert.Equal(["forward", "opensearch", "opensearch", "tail", "tail", "tail", "tail", "tail", "tail"], ValuesOf(configuration, "- name").Where(static name => name is "forward" or "opensearch" or "tail" or "exec" or "systemd" or "docker" or "syslog" or "tcp" or "http").Order(StringComparer.Ordinal));
        Assert.Equal(ReadFiles, ValuesOf(configuration, "path").Order(StringComparer.Ordinal));
        Assert.DoesNotContain("postgres", configuration, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("nginx/", configuration, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("audit", configuration, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Another_container_cannot_write_as_a_process_of_the_cabinet()
    {
        var configuration = Settings("fluent-bit", "fluent-bit.yaml");
        var script = Read("fluent-bit", "odc.lua");

        Assert.Equal(["infra."], ValuesOf(configuration, "tag_prefix"));
        Assert.Contains("local INFRASTRUCTURE = { proxy = true, rabbitmq = true, valkey = true, clamd = true }", script, StringComparison.Ordinal);

        // The error log of nginx is the error stream of its container.
        Assert.Contains("if service == \"proxy\" and record.source ~= \"stdout\" then", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Fluent_Bit_loses_no_log_of_the_cabinet_and_checks_the_certificate_of_the_store()
    {
        var configuration = Settings("fluent-bit", "fluent-bit.yaml");

        Assert.Equal(["no_limits", "no_limits"], ValuesOf(configuration, "retry_limit"));
        Assert.Equal(["on", "on"], ValuesOf(configuration, "tls"));
        Assert.Equal(["on", "on"], ValuesOf(configuration, "tls.verify"));
        Assert.Equal(["on", "on"], ValuesOf(configuration, "tls.verify_hostname"));
        Assert.Equal(["odc_ingest", "odc_ingest"], ValuesOf(configuration, "http_user"));
        Assert.Equal(["${ODC_INGEST_PASSWORD}", "${ODC_INGEST_PASSWORD}"], ValuesOf(configuration, "http_passwd"));
        Assert.Equal(["filesystem", "filesystem", "filesystem", "filesystem", "filesystem", "filesystem", "filesystem"], ValuesOf(configuration, "storage.type"));

        // A limit of the buffer drops the oldest events: only what has no file to be read again from may have one.
        Assert.Single(ValuesOf(configuration, "storage.total_limit_size"));
        Assert.True(configuration.IndexOf("storage.total_limit_size", StringComparison.Ordinal) > configuration.IndexOf("logstash_prefix: odc-logs-infra", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_field_of_an_event_is_masked_and_mapped()
    {
        var script = Read("fluent-bit", "odc.lua");
        var named = NamedField().Matches(script).Select(static match => match.Groups["name"].Value).ToList();
        var mapped = MappingOf("odc-logs-app").EnumerateObject().Select(static field => field.Name).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(12, named.Count);
        Assert.All(named, name => Assert.Contains(name, mapped));
        Assert.All(["level", "message", "message_template", "exception", "trace_id", "span_id", "service", "properties"], name => Assert.Contains(name, mapped));
        Assert.All(["/verify/", "/verification/", "%2fverify%2f", "%2fverification%2f"], marker => Assert.Contains($"\"{marker}\"", script, StringComparison.Ordinal));
    }

    [Fact]
    public void The_account_of_Fluent_Bit_only_adds_logs()
    {
        var roles = Settings("opensearch", "security", "roles.yml");
        var ingest = SectionOf(roles, "odc_ingest");

        Assert.Equal(["odc-logs-*"], ItemsOf(ingest, "index_patterns"));
        Assert.Equal(["indices:data/write/bulk"], ItemsOf(ingest, "cluster_permissions"));
        Assert.Equal(["indices:admin/create", "indices:data/write/index", "indices:data/write/bulk*"], ItemsOf(ingest, "allowed_actions"));
    }

    [Fact]
    public void The_account_of_the_operator_only_reads_logs()
    {
        var reader = SectionOf(Settings("opensearch", "security", "roles.yml"), "odc_reader");

        Assert.Equal(["odc-logs-*"], ItemsOf(reader, "index_patterns"));
        Assert.Equal(["cluster_composite_ops_ro"], ItemsOf(reader, "cluster_permissions"));
        Assert.Equal(["read"], ItemsOf(reader, "allowed_actions"));
    }

    [Fact]
    public void No_account_has_every_right_or_comes_with_a_password()
    {
        var mapping = Settings("opensearch", "security", "roles_mapping.yml");
        var users = Settings("opensearch", "security", "internal_users.yml");

        Assert.Equal(["odc_ingest", "odc_reader", "kibana_user", "kibana_server"], SectionsOf(mapping));
        Assert.Equal(["odc_ingest"], ItemsOf(SectionOf(mapping, "odc_ingest"), "users"));
        Assert.Equal(["odc_dashboards"], ItemsOf(SectionOf(mapping, "kibana_server"), "users"));
        Assert.Equal(["odc_ingest", "odc_reader", "odc_dashboards"], SectionsOf(users));
        Assert.Equal(["${envbc.ODC_INGEST_PASSWORD}", "${envbc.ODC_READER_PASSWORD}", "${envbc.ODC_DASHBOARDS_PASSWORD}"], ValuesOf(users, "hash"));
        Assert.DoesNotContain("$2", users, StringComparison.Ordinal);
    }

    [Fact]
    public void The_store_is_secured_and_knows_no_demonstration_accounts()
    {
        var node = Settings("opensearch", "opensearch.yml");
        var access = Settings("opensearch", "security", "config.yml");

        Assert.DoesNotContain("plugins.security.disabled", node, StringComparison.Ordinal);
        Assert.Equal(["true"], ValuesOf(node, "plugins.security.ssl.http.enabled"));
        Assert.Equal(["true"], ValuesOf(node, "transport.ssl.enforce_hostname_verification"));
        Assert.Equal(["false"], ValuesOf(node, "plugins.security.allow_unsafe_democertificates"));
        Assert.Equal(["false"], ValuesOf(node, "plugins.security.allow_default_init_securityindex"));
        Assert.Equal(["CN=opensearch-admin"], ItemsOf(node, "plugins.security.authcz.admin_dn"));
        Assert.Equal(["CN=opensearch"], ItemsOf(node, "plugins.security.nodes_dn"));
        Assert.All(["kirk", "esnode", "TLSv1.1"], word => Assert.DoesNotContain(word, node, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["false"], ValuesOf(access, "anonymous_auth_enabled"));

        // The script checks the certificate's name too, and leaves no account but those of the files.
        var script = Settings("opensearch", "init.sh");
        Assert.DoesNotContain("-nhnv", script, StringComparison.Ordinal);
        Assert.DoesNotContain("--insecure", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Dashboards_asks_who_reads_and_checks_the_certificate_of_the_store()
    {
        var dashboards = Settings("dashboards", "opensearch_dashboards.yml");

        Assert.Equal(["full"], ValuesOf(dashboards, "opensearch.ssl.verificationMode"));
        Assert.Equal(["odc_dashboards"], ValuesOf(dashboards, "opensearch.username"));
        Assert.Equal(["${ODC_DASHBOARDS_PASSWORD}"], ValuesOf(dashboards, "opensearch.password"));
        Assert.Equal(["false"], ValuesOf(dashboards, "opensearch_security.auth.anonymous_auth_enabled"));
        Assert.Equal(["basicauth"], ValuesOf(dashboards, "opensearch_security.auth.type"));
    }

    [Theory]
    [InlineData("odc-logs-app")]
    [InlineData("odc-logs-infra")]
    public void An_index_has_one_shard_without_replicas_and_takes_no_new_fields(string name)
    {
        using var template = Json("templates", name);
        var root = template.RootElement;
        var index = root.GetProperty("template").GetProperty("settings").GetProperty("index");

        Assert.Equal($"{name}-*", Assert.Single(root.GetProperty("index_patterns").EnumerateArray()).GetString());
        Assert.Equal(1, index.GetProperty("number_of_shards").GetInt32());
        Assert.Equal(0, index.GetProperty("number_of_replicas").GetInt32());
        Assert.False(root.GetProperty("template").GetProperty("mappings").GetProperty("dynamic").GetBoolean());
    }

    [Fact]
    public void The_properties_of_an_event_are_one_field()
    {
        Assert.Equal("flat_object", MappingOf("odc-logs-app").GetProperty("properties").GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("odc-logs-app", "31d")]
    [InlineData("odc-logs-infra", "14d")]
    public void The_logs_are_deleted_in_time(string name, string age)
    {
        using var file = Json("policies", name);
        var policy = file.RootElement.GetProperty("policy");
        var states = policy.GetProperty("states").EnumerateArray().ToDictionary(static state => state.GetProperty("name").GetString()!, StringComparer.Ordinal);
        var transition = Assert.Single(states[policy.GetProperty("default_state").GetString()!].GetProperty("transitions").EnumerateArray());
        var last = states[transition.GetProperty("state_name").GetString()!];

        Assert.Equal(age, transition.GetProperty("conditions").GetProperty("min_index_age").GetString());
        Assert.True(Assert.Single(last.GetProperty("actions").EnumerateArray()).TryGetProperty("delete", out _));
        Assert.Equal($"{name}-*", Assert.Single(Assert.Single(policy.GetProperty("ism_template").EnumerateArray()).GetProperty("index_patterns").EnumerateArray()).GetString());
    }

    [Theory]
    [InlineData("/verify/ORG-ABCD-EFGH", "/verify/***")]
    [InlineData("/Verify/ORG-ABCD-EFGH", "/Verify/***")]
    [InlineData("/o/ORG/api/v1/verification/ORG-ABCD", "/o/ORG/api/v1/verification/***")]
    [InlineData("/verify/ORG-ABCD/verify/x", "/verify/***")]
    [InlineData("/api/v1/documents", "/api/v1/documents")]
    [InlineData("/verify/", "/verify/")]
    public void The_proxy_logs_no_code_of_a_printed_copy(string address, string logged)
    {
        var file = Settings("nginx", "log-format.conf");
        var rule = MaskRule().Match(file);

        Assert.True(rule.Success);
        var match = Regex.Match(address, rule.Groups["pattern"].Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        Assert.Equal(logged, match.Success ? $"{match.Groups["odc_open"].Value}***" : address);
    }

    [Fact]
    public void The_proxy_logs_no_parameters_of_a_request()
    {
        var file = Settings("nginx", "log-format.conf");

        Assert.Contains("log_format odc_json escape=json", file, StringComparison.Ordinal);
        Assert.Contains("\"path\":\"$odc_logged_uri\"", file, StringComparison.Ordinal);
        Assert.DoesNotMatch(ForbiddenVariable(), file);
    }

    /// <summary>
    /// The whole text of a file of the stack.
    /// </summary>
    /// <param name="path">The parts of its path below <c>deploy/stack</c>.</param>
    /// <returns>The text.</returns>
    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([ServerAssemblies.RepositoryRoot(), "deploy", "stack", .. path]));

    /// <summary>
    /// A file of the stack without the lines that are comments.
    /// </summary>
    /// <param name="path">The parts of its path below <c>deploy/stack</c>.</param>
    /// <returns>The lines that mean something, each ended by a line feed.</returns>
    private static string Settings(params string[] path) =>
        string.Join('\n', Read(path).ReplaceLineEndings("\n").Split('\n').Where(static line => !line.TrimStart().StartsWith('#')));

    /// <summary>
    /// The values of every line that sets a name, in their order.
    /// </summary>
    /// <param name="text">The text of a YAML file.</param>
    /// <param name="name">The name, with the dash of a list's item when it has one.</param>
    /// <returns>The values without quotes.</returns>
    private static List<string> ValuesOf(string text, string name) =>
    [
        .. text.Split('\n')
            .Select(static line => line.Trim())
            .Where(line => line.StartsWith($"{name}: ", StringComparison.Ordinal))
            .Select(line => line[(name.Length + 2)..].Trim('"')),
    ];

    /// <summary>
    /// The items of the lists under a name.
    /// </summary>
    /// <param name="text">The text of a YAML file or of a section of it.</param>
    /// <param name="name">The name of the list, with or without the dash of an item.</param>
    /// <returns>The items without quotes.</returns>
    private static List<string> ItemsOf(string text, string name) =>
    [
        .. text.Split('\n')
            .Select(static line => line.Trim())
            .SkipWhile(line => line != $"{name}:" && line != $"- {name}:")
            .Skip(1)
            .TakeWhile(static line => line.StartsWith("- ", StringComparison.Ordinal) && !line.EndsWith(':'))
            .Select(static line => line[2..].Trim('"')),
    ];

    /// <summary>
    /// The names at the beginning of a line, without the file's own description.
    /// </summary>
    /// <param name="text">The text of a YAML file.</param>
    /// <returns>The names in their order.</returns>
    private static List<string> SectionsOf(string text) =>
    [
        .. text.Split('\n')
            .Where(static line => line.Length > 1 && char.IsAsciiLetter(line[0]) && line.EndsWith(':'))
            .Select(static line => line[..^1]),
    ];

    /// <summary>
    /// The lines under a name that stands at the beginning of its line.
    /// </summary>
    /// <param name="text">The text of a YAML file.</param>
    /// <param name="name">The name.</param>
    /// <returns>The indented lines up to the next name.</returns>
    private static string SectionOf(string text, string name) =>
        string.Join('\n', text.Split('\n').SkipWhile(line => line != $"{name}:").Skip(1).TakeWhile(static line => line.Length == 0 || line[0] == ' '));

    /// <summary>
    /// A JSON file of the log store.
    /// </summary>
    /// <param name="folder">The folder below <c>deploy/stack/opensearch</c>.</param>
    /// <param name="name">The file's name without the extension.</param>
    /// <returns>The document, to be disposed of.</returns>
    private static JsonDocument Json(string folder, string name) => JsonDocument.Parse(Read("opensearch", folder, $"{name}.json"));

    /// <summary>
    /// The fields of an index.
    /// </summary>
    /// <param name="name">The name of its template.</param>
    /// <returns>The properties of the mapping.</returns>
    private static JsonElement MappingOf(string name)
    {
        using var template = Json("templates", name);
        return template.RootElement.GetProperty("template").GetProperty("mappings").GetProperty("properties").Clone();
    }

    /// <summary>
    /// A line of the table of the request's fields in <c>odc.lua</c>.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("""^    (?<name>[A-Za-z]+) = "(?:string|number)",$""", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NamedField();

    /// <summary>
    /// The rule of nginx that masks the code of a printed copy.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(""""^\s*"~\*(?<pattern>[^"]+)"\s+"\$\{odc_open\}\*\*\*";$"""", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MaskRule();

    /// <summary>
    /// The variables of nginx that carry the parameters of a request or its whole address.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\$(?:request\b|request_uri|args|query_string|http_referer|http_cookie|uri"")", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ForbiddenVariable();
}
