namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The samples of <c>deploy/</c>: an operator's command (<c>odc-command</c>) runs as isolated as the service
/// (<c>odc.service</c>, whose exposure CI measures with systemd-analyze, which cannot read the script; review OPS-N1), and so do
/// the worker (<c>odc-worker.service</c>) and the authentication server (<c>odc-auth.service</c>), which have a role, a port, a
/// log and an account of the broker of their own.
/// </summary>
public sealed class DeploymentSamplesTests
{
    /// <summary>
    /// The directives of the service a command has otherwise or not at all, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> Different = new(StringComparer.Ordinal)
    {
        ["Type"] = "a transient unit of systemd-run",
        ["User"] = "--uid",
        ["Group"] = "--gid",
        ["WorkingDirectory"] = "--working-directory",
        ["ExecStart"] = "the command itself",
        ["Environment"] = "--setenv",
        ["LoadCredentialEncrypted"] = "every file of the folder",
        ["Restart"] = "a command is not repeated",
        ["RestartSec"] = "a command is not repeated",
        ["RestartPreventExitStatus"] = "a command is not repeated",
        ["TimeoutStopSec"] = "systemd's own",
        ["ProtectHome"] = "read-only: a backup to restore may lie there",
        ["MemoryHigh"] = "a restore ended half way is worse than a slow machine",
        ["MemoryMax"] = "a restore ended half way is worse than a slow machine",
    };

    /// <summary>
    /// The directives of the service the worker has with other values, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> DifferentInWorker = new(StringComparer.Ordinal)
    {
        ["ExecStart"] = "a port of its own",
        ["Environment"] = "a role, a log and a broker's account of its own",
        ["LoadCredentialEncrypted"] = "secrets of its own",
        ["MemoryHigh"] = "it answers no requests",
        ["MemoryMax"] = "it answers no requests",
    };

    /// <summary>
    /// The directives of the service the authentication server has with other values, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> DifferentInAuth = new(StringComparer.Ordinal)
    {
        ["ExecStart"] = "a port of its own",
        ["Environment"] = "a role, the signing key, the back channel, a log and a broker's account of its own",
        ["LoadCredentialEncrypted"] = "secrets of its own",
        ["MemoryHigh"] = "it opens no files",
        ["MemoryMax"] = "it opens no files",
    };

    [Fact]
    public void A_command_of_the_operator_runs_as_isolated_as_the_service()
    {
        var command = File.ReadAllText(PathOf("odc-command"));
        var directives = ServiceDirectives("odc.service").Where(static line => !Different.ContainsKey(line.Split('=', 2)[0])).ToList();

        Assert.Contains("RestrictNamespaces=true", directives);
        Assert.All(directives, directive => Assert.True(
            command.Contains($"--property={directive} ", StringComparison.Ordinal) || command.Contains($"\"--property={directive}\" ", StringComparison.Ordinal),
            $"odc-command lacks {directive}"));
        Assert.Contains("--property=ProtectHome=read-only ", command, StringComparison.Ordinal);
    }

    [Fact]
    public void The_worker_runs_as_isolated_as_the_service()
    {
        var worker = ServiceDirectives("odc-worker.service");
        var service = ServiceDirectives("odc.service");

        var shared = service.Where(static line => !DifferentInWorker.ContainsKey(line.Split('=', 2)[0])).ToList();
        Assert.Contains("RestrictNamespaces=true", shared);
        Assert.All(shared, directive => Assert.Contains(directive, worker));

        // Nothing is loosened beside them: the only directive of the worker alone hides the key of the access tokens and the
        // certificates of the back channel.
        Assert.Equal(
            ["InaccessiblePaths=-/etc/odc/jwt-signing-key.pem -/etc/odc/auth-link"],
            worker.Where(line => !DifferentInWorker.ContainsKey(line.Split('=', 2)[0]) && !shared.Contains(line, StringComparer.Ordinal)));

        // The variables both need (the environment, the folder of the IIT modules, no debugger) are the same.
        Assert.All(service.Where(static line => line.StartsWith("Environment=", StringComparison.Ordinal)), variable => Assert.Contains(variable, worker));
        Assert.Single(worker, static line => line.StartsWith("MemoryHigh=", StringComparison.Ordinal));
        Assert.Single(worker, static line => line.StartsWith("MemoryMax=", StringComparison.Ordinal));
    }

    [Fact]
    public void The_worker_has_a_role_a_log_and_an_account_of_its_own_and_answers_only_this_machine()
    {
        var worker = ServiceDirectives("odc-worker.service");

        Assert.Contains("Environment=Hosting__Role=Worker", worker);
        Assert.Contains("Environment=Outbox__Delivery=Inline", worker);
        Assert.Contains("Environment=Broker__UserName=odc_worker", worker);
        Assert.Contains("Environment=Logs__FilePath=/var/log/odc/odc-worker-.log", worker);
        Assert.Equal(
            "ExecStart=/usr/bin/dotnet /opt/odc/current/ODC.Web.dll --urls http://127.0.0.1:8081",
            Assert.Single(worker, static line => line.StartsWith("ExecStart=", StringComparison.Ordinal)));
        Assert.DoesNotContain(worker, static line => line.Contains("Authentication__Jwt", StringComparison.Ordinal));
    }

    [Fact]
    public void The_workers_own_secrets_are_out_of_the_folder_the_commands_take_whole()
    {
        const string Common = "/etc/odc/credentials/";
        const string Own = "/etc/odc/credentials-worker/";
        var secrets = ServiceDirectives("odc-worker.service")
            .Where(static line => line.StartsWith("LoadCredentialEncrypted=", StringComparison.Ordinal))
            .Select(static line => line.Split('=', 2)[1].Split(':', 2))
            .ToDictionary(static parts => parts[0], static parts => parts[1], StringComparer.Ordinal);

        // systemd refuses a credential whose name is not the one it was encrypted under, and the name is the setting.
        Assert.All(secrets, static secret => Assert.Contains(secret.Value, new[] { Common + secret.Key, Own + secret.Key }));
        Assert.Equal(
            ["Broker__Password", "Realtime__Redis__ConnectionString"],
            secrets.Where(static secret => secret.Value.StartsWith(Own, StringComparison.Ordinal)).Select(static secret => secret.Key).Order(StringComparer.Ordinal));

        // The accounts of the databases and the certificate's password are those of the service.
        var service = ServiceDirectives("odc.service").Where(static line => line.StartsWith("LoadCredentialEncrypted=", StringComparison.Ordinal));
        Assert.All(service, directive => Assert.Contains(directive, ServiceDirectives("odc-worker.service")));

        var command = File.ReadAllText(PathOf("odc-command"));
        Assert.Contains("for file in /etc/odc/credentials/*; do", command, StringComparison.Ordinal);
    }

    [Fact]
    public void The_authentication_server_runs_as_isolated_as_the_service()
    {
        var auth = ServiceDirectives("odc-auth.service");
        var service = ServiceDirectives("odc.service");
        var shared = service.Where(static line => !DifferentInAuth.ContainsKey(line.Split('=', 2)[0])).ToList();

        Assert.Contains("RestrictNamespaces=true", shared);
        Assert.Equal(shared, auth.Where(static line => !DifferentInAuth.ContainsKey(line.Split('=', 2)[0])));
        Assert.All(service.Where(static line => line.StartsWith("Environment=", StringComparison.Ordinal)), variable => Assert.Contains(variable, auth));
        Assert.Single(auth, static line => line.StartsWith("MemoryHigh=", StringComparison.Ordinal));
        Assert.Single(auth, static line => line.StartsWith("MemoryMax=", StringComparison.Ordinal));
    }

    [Fact]
    public void The_authentication_server_alone_is_given_the_signing_key()
    {
        const string Key = "Environment=Authentication__Jwt__SigningKeyPath=/etc/odc/jwt-signing-key.pem";
        var auth = ServiceDirectives("odc-auth.service");
        var web = ServiceDirectives("odc.service.d/web.conf");

        Assert.Contains("Environment=Hosting__Role=Auth", auth);
        Assert.Contains(Key, auth);
        Assert.Contains("ExecStart=/usr/bin/dotnet /opt/odc/current/ODC.Web.dll --urls http://127.0.0.1:5001", auth);
        Assert.Contains("Environment=Logs__FilePath=/var/log/odc/odc-auth-.log", auth);
        Assert.Contains("Environment=Broker__UserName=odc_auth", auth);
        Assert.DoesNotContain(auth, static line => line.Contains("Email__Password", StringComparison.Ordinal));

        Assert.Contains("Environment=Hosting__Role=Web", web);
        Assert.DoesNotContain(web, static line => line.Contains("SigningKeyPath", StringComparison.Ordinal));
        Assert.Contains("Environment=Authentication__Jwt__VerificationKeyPaths__0=/etc/odc/jwt-public-key.pem", web);
        Assert.Contains("InaccessiblePaths=-/etc/odc/jwt-signing-key.pem -/etc/odc/auth-link/auth.key", web);
    }

    [Fact]
    public void The_web_process_calls_the_authentication_server_on_this_machine_alone()
    {
        var auth = ServiceDirectives("odc-auth.service");
        var web = ServiceDirectives("odc.service.d/web.conf");

        Assert.Contains("Environment=Authentication__Server__Listen=127.0.0.1:8444", auth);
        Assert.Contains("Environment=Authentication__Server__AllowedClients__0=odc-web", auth);
        Assert.Contains("Environment=Authentication__Server__Url=https://localhost:8444", web);

        // The filter of host names holds on that port too.
        Assert.Contains(auth, static line => line.StartsWith("Environment=\"AllowedHosts=", StringComparison.Ordinal) && line.EndsWith(";localhost\"", StringComparison.Ordinal));
    }

    [Fact]
    public void The_service_by_itself_is_the_one_process_that_does_everything()
    {
        var service = ServiceDirectives("odc.service");

        Assert.DoesNotContain(service, static line => line.Contains("Hosting__Role", StringComparison.Ordinal));
        Assert.DoesNotContain(service, static line => line.Contains("Authentication__Server", StringComparison.Ordinal));
    }

    [Fact]
    public void The_authentication_servers_own_secrets_are_out_of_the_folder_the_commands_take_whole()
    {
        var secrets = ServiceDirectives("odc-auth.service").Where(static line => line.StartsWith("LoadCredentialEncrypted=", StringComparison.Ordinal));

        Assert.Equal(
            [
                "LoadCredentialEncrypted=Broker__Password:/etc/odc/credentials-auth/Broker__Password",
                "LoadCredentialEncrypted=ConnectionStrings__Administration:/etc/odc/credentials/ConnectionStrings__Administration",
                "LoadCredentialEncrypted=ConnectionStrings__Database:/etc/odc/credentials/ConnectionStrings__Database",
                "LoadCredentialEncrypted=DataProtection__CertificatePassword:/etc/odc/credentials/DataProtection__CertificatePassword",
                "LoadCredentialEncrypted=Realtime__Redis__ConnectionString:/etc/odc/credentials-auth/Realtime__Redis__ConnectionString",
            ],
            secrets.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The directives of the section <c>[Service]</c> of a unit, without the comments.
    /// </summary>
    /// <param name="unit">The file's name.</param>
    /// <returns>The lines.</returns>
    private static List<string> ServiceDirectives(string unit)
        =>
        [
            .. File.ReadAllLines(PathOf(unit))
                .SkipWhile(static line => line != "[Service]")
                .Skip(1)
                .TakeWhile(static line => !line.StartsWith('['))
                .Where(static line => line.Length > 0 && !line.StartsWith('#')),
        ];

    /// <summary>
    /// Where a sample lies.
    /// </summary>
    /// <param name="name">The file's name in <c>deploy/</c>.</param>
    /// <returns>The path.</returns>
    private static string PathOf(string name) => Path.Combine(ServerAssemblies.RepositoryRoot(), "deploy", name);
}
