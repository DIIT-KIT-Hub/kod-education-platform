using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Email;
using ODC.Web.Hosting;
using ODC.Web.Realtime;

namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// The whole cabinet in memory (the real <c>Program</c>: migrations, seeding, middleware, endpoints, background services)
/// on a throwaway PostgreSQL database, with its own JWT signing key, e-mails written to a folder, a movable clock and no
/// calls to the internet. The server comes from <c>ODC_TEST_DATABASE</c> (a connection string; CI) or from the developer's
/// user secrets of ODC.Web (<c>ConnectionStrings:Administration</c>, else <c>ConnectionStrings:Database</c>); only the
/// database name is replaced, so the developer's data
/// is never touched. Without either the tests skip. The servers of the certification authorities the signing relay talks
/// to are a fake (<see cref="CaServers"/>). The collection's host runs in Development; a test may start another one in
/// Production (<see cref="InProductionAsync"/>) with its own databases and the settings a production start requires.
/// </summary>
public sealed class OdcApplication : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>
    /// The e-mail of the first system administrator (created without a password, activated by e-mail).
    /// </summary>
    public const string AdminEmail = "admin@odc.local";

    /// <summary>
    /// The user-secrets id of ODC.Web.
    /// </summary>
    private const string WebSecretsId = "odc-web-3b8f9c52-6a41-4e0b-9d7e-2f5c1a7e8d10";

    /// <summary>
    /// The public name of the site in Production (HSTS is never sent to <c>localhost</c>).
    /// </summary>
    private const string ProductionHost = "odc.example.com";

    /// <summary>
    /// The connection string of the test database, or null when no server is configured.
    /// </summary>
    private readonly string? _connectionString;

    /// <summary>
    /// The temporary folder of this run: e-mails, files, keys, logs and an empty client.
    /// </summary>
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"odc-it-{Guid.NewGuid():N}");

    /// <summary>
    /// The environment of the host.
    /// </summary>
    private readonly string _environment;

    /// <summary>
    /// The password of the Data Protection certificate (Production only).
    /// </summary>
    private readonly string _certificatePassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    /// <summary>
    /// The last remote address handed to a client.
    /// </summary>
    private int _lastAddress;

    /// <summary>
    /// Initializes a new instance of the <see cref="OdcApplication"/> class: the shared host, in Development.
    /// </summary>
    public OdcApplication()
        : this(Environments.Development)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OdcApplication"/> class.
    /// </summary>
    /// <param name="environment">The environment of the host.</param>
    private OdcApplication(string environment)
    {
        _environment = environment;

        // The account of ConnectionStrings:Administration when set: it has CREATEDB and CREATEROLE, like CI's account,
        // while a master's owner set up as in production has neither (docs/DEPLOYMENT.md).
        var secrets = new ConfigurationBuilder().AddUserSecrets(WebSecretsId).Build();
        var configured = Environment.GetEnvironmentVariable("ODC_TEST_DATABASE")
            ?? (secrets.GetConnectionString("Administration") is { Length: > 0 } administration ? administration : secrets.GetConnectionString("Database"));
        if (!string.IsNullOrWhiteSpace(configured))
        {
            _connectionString = new NpgsqlConnectionStringBuilder(configured)
            {
                Database = $"odc_it_{Guid.NewGuid():N}",
                Options = "-c synchronous_commit=off",
            }.ConnectionString;
        }

        // Upper and lower case, digits and more than five distinct characters, as the password rules require.
        DemoPassword = $"Demo-{Guid.NewGuid():N}"[..20] + "Aa7";
        Mailbox = new Mailbox(Path.Combine(_folder, "mail"));
        Accounts = new Accounts(this);
        IdentityProvider = new FakeIdentityProvider(Clock);
    }

    /// <summary>
    /// Gets the fake servers of the certification authorities (OCSP, TSP, CMP) behind the signing relay.
    /// </summary>
    public CaServers CaServers { get; } = new();

    /// <summary>
    /// Gets the clock of the application.
    /// </summary>
    public TestClock Clock { get; } = new();

    /// <summary>
    /// Gets the certification authority the application trusts besides the trust list (qualified keys of the tests).
    /// </summary>
    public TestAuthority Authority { get; } = new();

    /// <summary>
    /// Gets the folder the application writes its e-mails to.
    /// </summary>
    public Mailbox Mailbox { get; }

    /// <summary>
    /// Gets the sign-in helpers (authenticator keys, activation, photos).
    /// </summary>
    public Accounts Accounts { get; }

    /// <summary>
    /// Gets the provider organizations sign their people in with.
    /// </summary>
    public FakeIdentityProvider IdentityProvider { get; }

    /// <summary>
    /// Gets the password of the demo accounts (<c>Seed:DemoPassword</c>), different on every run.
    /// </summary>
    public string DemoPassword { get; }

    /// <summary>
    /// Gets the folder of the private files (a folder per organization and one of the platform).
    /// </summary>
    public string StorageRoot => Path.Combine(_folder, "storage");

    /// <summary>
    /// Gets the folder of <c>pg_dump</c> and <c>pg_restore</c> (<c>ODC_TEST_PG_TOOLS</c>, else the newest PostgreSQL
    /// installation: <c>Program Files/PostgreSQL/*/bin</c> on Windows, <c>/usr/lib/postgresql/*/bin</c> on Linux), or null
    /// when they are not found (the backup tests skip, and fail on the build server).
    /// </summary>
    public string? PostgresTools { get; } = FindPostgresTools();

    /// <summary>
    /// Gets a connection string of the test server with the master's account to the database <c>postgres</c> (to look at
    /// databases and roles).
    /// </summary>
    public string AdministrationConnectionString
        => new NpgsqlConnectionStringBuilder(_connectionString) { Database = "postgres", Pooling = false }.ConnectionString;

    /// <summary>
    /// Gets the directory organizations sign their people in with.
    /// </summary>
    internal FakeDirectory LdapDirectory { get; } = new();

    /// <summary>
    /// Gets a value indicating whether a PostgreSQL server is configured (without one the tests skip).
    /// </summary>
    internal bool HasServer => _connectionString is not null;

    /// <summary>
    /// Gets the temporary folder of this run (<see cref="PrepareAsync"/> creates it).
    /// </summary>
    internal string Folder => _folder;

    /// <summary>
    /// Gets the file of the key that signs the access tokens.
    /// </summary>
    internal string SigningKeyPath => Path.Combine(_folder, "jwt.pem");

    /// <summary>
    /// Starts another host in Production on databases of its own: no demo data, a public https address, Data Protection
    /// keys encrypted with a certificate. Dispose it at the end of the test (it drops its databases).
    /// </summary>
    /// <returns>The started host.</returns>
    public static async Task<OdcApplication> InProductionAsync()
    {
        // A start in Production refuses a runtime without the security fixes this release relies on (RuntimeVersion,
        // review R7-V03): such a machine cannot start one at all (the build server must have the runtime: it fails there).
        var refusal = RuntimeVersion.Judge(Environment.Version, RuntimeVersion.AspNetCoreVersion(), null, development: false).Refusal;
        Required.SkipWhen(refusal is not null, $"{refusal} A host in Production does not start on this machine.");
        var production = new OdcApplication(Environments.Production);
        production.RequireServer();
        await production.InitializeAsync();
        return production;
    }

    /// <summary>
    /// Skips the current test when no PostgreSQL server is configured.
    /// </summary>
    public void RequireServer()
        => Required.SkipWhen(_connectionString is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

    /// <summary>
    /// Creates a client that keeps cookies like a browser and has a remote address of its own.
    /// </summary>
    /// <returns>The client.</returns>
    public ApiClient CreateApiClient()
    {
        RequireServer();
        var cookies = new CookieContainer();
        var host = _environment == Environments.Production ? ProductionHost : "localhost";
        var http = CreateDefaultClient(new Uri($"https://{host}"), new CookieContainerHandler(cookies));
        var number = Interlocked.Increment(ref _lastAddress);
        var address = $"10.{(number >> 16) & 255}.{(number >> 8) & 255}.{number & 255}";
        http.DefaultRequestHeaders.Add(ClientAddressStartupFilter.HeaderName, address);
        return new ApiClient(http, cookies, address);
    }

    /// <summary>
    /// Creates a connection to the live hub of a browser (its cookies and address) over long polling, as the client
    /// falls back to without WebSockets; the test server has none.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <param name="prefix">The organization's address prefix (<c>/o/CODE</c>) or nothing.</param>
    /// <returns>The connection (not started).</returns>
    public HubConnection LiveConnection(ApiClient browser, string prefix = "")
    {
        ArgumentNullException.ThrowIfNull(browser);
        return new HubConnectionBuilder()
            .WithUrl(new Uri($"https://localhost{prefix}{LiveHub.Route}"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => new CookieContainerHandler(browser.Cookies) { InnerHandler = Server.CreateHandler() };
                options.Headers[ClientAddressStartupFilter.HeaderName] = browser.Address;
            })
            .Build();
    }

    /// <summary>
    /// Waits until every e-mail queued so far has gone out (into the mailbox), instead of pausing and hoping: a marker
    /// e-mail queued now leaves the queue after every earlier one, and once it is in the mailbox nothing older is due in
    /// the outbox table any more.
    /// </summary>
    /// <returns>A task.</returns>
    public async Task MailSettledAsync()
    {
        var marker = $"settled-{Guid.NewGuid():N}@odc.local";
        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IEmailOutbox>().SendAsync([new EmailMessage(marker, "ODC", "Marker", "<p>Marker</p>", "Marker")], TestContext.Current.CancellationToken);
        }

        await Mailbox.WaitForAsync(marker);
        await Eventually.UntilAsync(
            async () => !await InScopeAsync(static s => s.GetRequiredService<MasterDbContext>().OutboxEmails.AnyAsync(static e => e.FailedAt == null, TestContext.Current.CancellationToken)),
            TimeSpan.FromSeconds(15),
            "The e-mail queue drained");
    }

    /// <summary>
    /// Runs code against the application's services in a scope of its own (to look into the database).
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">The code.</param>
    /// <returns>Its result.</returns>
    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        if (_connectionString is null)
        {
            return;
        }

        await PrepareAsync();

        // Starting the server runs the migrations and the seeding, as the real start does.
        _ = Server;
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Authority.Dispose();
        IdentityProvider.Dispose();
        if (_connectionString is null)
        {
            return;
        }

        // Pooled connections keep the databases open: close them, then drop each as the cabinet does (never WITH (FORCE):
        // TestDatabases). Every organization's database is named after the master one (<master>_org_<code>,
        // OrganizationDatabases).
        NpgsqlConnection.ClearAllPools();
        var builder = new NpgsqlConnectionStringBuilder(_connectionString);
        var name = builder.Database;
        builder.Database = "postgres";
        await using (var connection = new NpgsqlConnection(builder.ConnectionString))
        {
            await connection.OpenAsync(CancellationToken.None);
            var databases = new List<string>();
            await using (var list = connection.CreateCommand())
            {
                list.CommandText = "SELECT datname FROM pg_database WHERE datname = @name OR starts_with(datname, @prefix)";
                list.Parameters.AddWithValue("name", name!);
                list.Parameters.AddWithValue("prefix", name + "_org_");
                await using var reader = await list.ExecuteReaderAsync(CancellationToken.None);
                while (await reader.ReadAsync(CancellationToken.None))
                {
                    databases.Add(reader.GetString(0));
                }
            }

            foreach (var database in databases)
            {
                await TestDatabases.DropAsync(connection, database, CancellationToken.None);
            }

            // Roles belong to the server, not to a database: every organization's database has an owner and an application
            // role named after it (<database>_owner, <database>_app), and the master an application role (<master>_app).
            var roles = new List<string>();
            await using (var list = connection.CreateCommand())
            {
                list.CommandText = "SELECT rolname FROM pg_roles WHERE starts_with(rolname, @prefix) OR rolname = @app";
                list.Parameters.AddWithValue("prefix", name + "_org_");
                list.Parameters.AddWithValue("app", MasterDatabase.ApplicationRoleOf(name!));
                await using var reader = await list.ExecuteReaderAsync(CancellationToken.None);
                while (await reader.ReadAsync(CancellationToken.None))
                {
                    roles.Add(reader.GetString(0));
                }
            }

            foreach (var role in roles)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = $"DROP ROLE IF EXISTS \"{role}\"";
                await command.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }

        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A log file still held open: the system cleans its temporary directory.
        }
    }

    /// <summary>
    /// Writes the files a host of this run reads — the keys, the certificates and an empty client — and starts nothing.
    /// <see cref="SplitCabinet"/> starts hosts of its own on them (<c>WithWebHostBuilder</c>): they share the database, the
    /// clock and the fakes of this application, and its disposal removes them all.
    /// </summary>
    /// <returns>A task.</returns>
    internal async Task PrepareAsync()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "spa"));
        await File.WriteAllTextAsync(Path.Combine(_folder, "spa", "index.html"), "<!doctype html><title>ODC</title>", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_folder, "spa", "manifest.webmanifest"), "{}", TestContext.Current.CancellationToken);
        Directory.CreateDirectory(Path.Combine(_folder, "spa", "assets", "pdf", "1.0.0"));
        await File.WriteAllBytesAsync(Path.Combine(_folder, "spa", "assets", "pdf", "1.0.0", "Adobe-Japan1-UCS2.bcmap"), [1, 2, 3], TestContext.Current.CancellationToken);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await File.WriteAllTextAsync(SigningKeyPath, key.ExportPkcs8PrivateKeyPem(), TestContext.Current.CancellationToken);
        if (!OperatingSystem.IsWindows())
        {
            // The start refuses a private key other accounts may read (JwtKeyFile).
            File.SetUnixFileMode(SigningKeyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        await File.WriteAllTextAsync(Path.Combine(_folder, "test-ca.pem"), Authority.Root.ExportCertificatePem(), TestContext.Current.CancellationToken);
        if (_environment == Environments.Production)
        {
            using var rsa = RSA.Create(3072);
            var request = new CertificateRequest("CN=ODC Data Protection (tests)", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
            await File.WriteAllBytesAsync(Path.Combine(_folder, "data-protection.pfx"), certificate.Export(X509ContentType.Pfx, _certificatePassword), TestContext.Current.CancellationToken);
        }
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Development: Data Protection keys may stay unencrypted off Windows (CI); the settings below replace what
        // appsettings.Development.json and the user secrets would bring.
        builder.UseEnvironment(_environment);
        foreach (var (key, value) in Settings())
        {
            builder.UseSetting(key, value);
        }

        if (_environment == Environments.Production)
        {
            foreach (var (key, value) in ProductionSettings())
            {
                builder.UseSetting(key, value);
            }
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IStartupFilter, ClientAddressStartupFilter>();

            // The relay's own connection rules (public addresses only) are bypassed: its requests reach the fake servers.
            services.AddHttpClient(EuSignRelay.HttpClientName).ConfigurePrimaryHttpMessageHandler(CaServers.Handler);

            // So are those of the sign-in providers.
            services.AddHttpClient(SsoClient.ClientName).ConfigurePrimaryHttpMessageHandler(IdentityProvider.Handler);

            // And no directory is connected to.
            services.AddSingleton<ILdapClient>(LdapDirectory);
        });
    }

    /// <summary>
    /// Finds the folder of the PostgreSQL tools.
    /// </summary>
    /// <returns>The folder, or null.</returns>
    private static string? FindPostgresTools()
    {
        if (Environment.GetEnvironmentVariable("ODC_TEST_PG_TOOLS") is { Length: > 0 } configured)
        {
            return configured;
        }

        var installed = OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL")
            : "/usr/lib/postgresql";
        return Directory.Exists(installed)
            ? Directory.EnumerateDirectories(installed)
                .Select(static d => Path.Combine(d, "bin"))
                .Where(static d => File.Exists(Path.Combine(d, OperatingSystem.IsWindows() ? "pg_dump.exe" : "pg_dump")))
                .OrderByDescending(static d => int.TryParse(Path.GetFileName(Path.GetDirectoryName(d)), CultureInfo.InvariantCulture, out var version) ? version : 0)
                .FirstOrDefault()
            : null;
    }

    /// <summary>
    /// The configuration of the application under test.
    /// </summary>
    /// <returns>The settings.</returns>
    private Dictionary<string, string?> Settings() => new(StringComparer.Ordinal)
    {
        ["ConnectionStrings:Database"] = _connectionString,
        ["Seed:AdminEmail"] = AdminEmail,
        ["Seed:DemoData"] = "true",
        ["Seed:DemoPassword"] = DemoPassword,
        ["Email:Host"] = string.Empty,
        ["Email:FromAddress"] = "odc@odc.local",
        ["Email:PickupDirectory"] = Mailbox.Folder,
        ["Email:SiteUrl"] = "https://localhost",
        ["Authentication:Jwt:SigningKeyPath"] = SigningKeyPath,
        ["Authentication:Passwords:CheckBreachedPasswords"] = "false",
        ["Authentication:Activation:MinimumRequestDuration"] = "00:00:00",
        ["Authentication:Ldap:AllowedHosts:0"] = FakeDirectory.Host,
        ["Authentication:Ldap:MinimumRequestDuration"] = "00:00:00",
        ["DataProtection:CertificatePath"] = string.Empty,
        ["Storage:PrivateRoot"] = Path.Combine(_folder, "storage"),

        // How full the disk of the machine that runs the tests is does not matter to them (StorageSpaceTests).
        ["Storage:AttachmentReserveMegabytes"] = "0",

        // A fast machine sends more than a person: the isolation matrix would be told 429 and prove nothing (review R7-F03).
        ["RateLimits:Api"] = "100000",
        ["Signing:TrustList:RefreshInterval"] = "00:00:00",
        ["Signing:TrustList:CacheFolder"] = Path.Combine(_folder, "eusign"),
        ["Signing:AdditionalTrustAnchors:0"] = Path.Combine(_folder, "test-ca.pem"),
        ["Signing:CheckRevocation"] = "false",
        ["Documents:External:Enabled"] = "true",
        ["Documents:External:SenderDomainVerified"] = "true",
        ["Signing:AllowedHosts:0"] = CaServers.Host,
        ["Signing:ProxyTimeoutSeconds"] = "5",
        ["Logs:FilePath"] = Path.Combine(_folder, "logs", "odc-.log"),
        ["Spa:Root"] = Path.Combine(_folder, "spa"),
        ["Serilog:MinimumLevel:Default"] = "Warning",
        ["Organizations:BackupRoot"] = Path.Combine(_folder, "backups"),
        ["Organizations:PostgresTools"] = PostgresTools ?? string.Empty,

        // A start that meets an organization's lifecycle lock held by a test puts its preparation off after two seconds
        // (review R4-Y04), not after the default half minute.
        ["Organizations:StartLockWaitSeconds"] = "2",

        // The isolation tests make a connection of the fund each.
        ["Integrations:Scim:MaxPerOrganization"] = "50",
    };

    /// <summary>
    /// What a production start requires instead of the development settings (SettingsValidation): no demo data, the first
    /// administrator at a real domain, the public https address of the site, its host allowed, the Data Protection
    /// certificate.
    /// </summary>
    /// <returns>The settings.</returns>
    private Dictionary<string, string?> ProductionSettings() => new(StringComparer.Ordinal)
    {
        ["Seed:DemoData"] = "false",
        ["Seed:AdminEmail"] = "admin@example.com",
        ["Email:SiteUrl"] = $"https://{ProductionHost}",
        ["AllowedHosts"] = ProductionHost,
        ["DataProtection:CertificatePath"] = Path.Combine(_folder, "data-protection.pfx"),
        ["DataProtection:CertificatePassword"] = _certificatePassword,
        ["Signing:AdditionalTrustAnchors:0"] = string.Empty,
        ["Signing:CheckRevocation"] = "true",
    };
}
