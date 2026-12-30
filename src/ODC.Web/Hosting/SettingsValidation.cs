using System.Net;
using System.Text;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.Passwords;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;
using ODC.Web.Logging;
using ODC.Web.Realtime;
using ODC.Web.Spa;
using ODC.Web.Telemetry;

namespace ODC.Web.Hosting;

/// <summary>
/// The settings are checked when the app starts (<c>Program</c> runs the checks right after the host is built, before
/// the databases or an operator command), not when a request first needs them: a value that does not bind or breaks a
/// data annotation stops the start, and outside Development so do the settings that would run the system with a
/// developer's defaults — a site address on the local machine (it goes into the links of e-mails), demo data, a first
/// administrator at a <c>.local</c> address —, or let somebody on the way read what it sends: PostgreSQL, a mail server
/// or an OpenTelemetry collector on another machine without TLS (audit finding DB-02). The relaxations of a developer's machine live in
/// <c>appsettings.Development.json</c> only.
/// </summary>
public static class SettingsValidation
{
    /// <summary>
    /// Registers the checks.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="isCommand">Whether an operator's command runs instead of the cabinet (<see cref="StartPurpose"/>).</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddSettingsValidation(this IServiceCollection services, bool isCommand = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton(new StartPurpose(isCommand));
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailSettings>();
        services.AddSingleton<IValidateOptions<SeedOptions>, SeedSettings>();
        services.AddSingleton<IValidateOptions<SessionLifetimeOptions>, SessionSettings>();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtSettings>();
        services.AddSingleton<IValidateOptions<OrganizationOptions>, OrganizationSettings>();
        services.AddSingleton<IValidateOptions<HostFilteringOptions>, HostSettings>();
        services.AddSingleton<IValidateOptions<HstsOptions>, HstsSettings>();
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseSettings>();
        services.AddSingleton<IValidateOptions<AntivirusOptions>, AntivirusSettings>();
        services.AddSingleton<IValidateOptions<StorageOptions>, ObjectStorageSettings>();
        services.AddSingleton<IValidateOptions<RealtimeOptions>, RealtimeSettings>();
        services.AddSingleton<IValidateOptions<TelemetryOptions>, TelemetrySettings>();
        services.AddSingleton<IValidateOptions<BrokerOptions>, BrokerSettings>();
        services.AddSingleton<IValidateOptions<OutboxOptions>, OutboxSettings>();

        // Every section of the platform (the modules check theirs): it must bind (a wrong time span or number stops the start, not a request) and keep its ranges.
        services.AddOptions<EmailOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<SeedOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<SessionLifetimeOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<OrganizationOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<BackupOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<MaintenanceOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<DatabaseOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<PasswordSecurityOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<AccountLockoutOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<AuditChainOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<JwtOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<DeviceBindingOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<StorageOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<StorageQuotaOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<JobOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<ImageProcessingOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<AntivirusOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<SpaOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<LoggingOptions>().BindConfiguration(LoggingOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RealtimeOptions>().BindConfiguration(RealtimeOptions.SectionName).ValidateOnStart();
        services.AddOptions<BrokerOptions>().ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<OutboxOptions>().ValidateOnStart();
        services.AddOptions<HostFilteringOptions>().ValidateOnStart();
        services.AddOptions<HstsOptions>().ValidateOnStart();
        return services;
    }

    /// <summary>
    /// Runs the checks at once (the host would run them only when it starts serving, after the databases were migrated
    /// and seeded with the wrong settings).
    /// </summary>
    /// <param name="services">The application's services.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="OptionsValidationException">A setting is wrong.</exception>
    public static async Task ValidateSettingsAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.GetService<IAsyncStartupValidator>() is { } validator)
        {
            await validator.ValidateAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Whether a host is the local machine.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <returns>The result.</returns>
    internal static bool IsLocal(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));

    /// <summary>
    /// The site address: absolute; outside Development https and not the local machine. The sender, if set: a plain
    /// address by the rule of every address of the cabinet, in every environment (review R4-X06: a name written with it,
    /// <c>КОД &lt;no-reply@…&gt;</c>, let the start pass and killed every e-mail of the queue).
    /// </summary>
    /// <param name="environment">The host environment.</param>
    internal sealed class EmailSettings(IHostEnvironment environment) : IValidateOptions<EmailOptions>
    {
        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, EmailOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (!Uri.TryCreate(options.SiteUrl, UriKind.Absolute, out var site) || site.Scheme is not ("https" or "http"))
            {
                return ValidateOptionsResult.Fail("Email:SiteUrl must be the absolute address of the site (https://…): it goes into the links of e-mails.");
            }

            if (!string.IsNullOrWhiteSpace(options.FromAddress) && EmailAddress.NormalizeSender(options.FromAddress) is null)
            {
                return ValidateOptionsResult.Fail("Email:FromAddress must be a plain e-mail address (no-reply@example.gov.ua) with Latin characters before the @; the sender's name belongs in Email:FromName.");
            }

            if (Encoding.UTF8.GetByteCount(options.SiteUrl) > EmailOptions.SiteUrlMaxLength)
            {
                return ValidateOptionsResult.Fail($"Email:SiteUrl is longer than {EmailOptions.SiteUrlMaxLength} bytes.");
            }

            if (!string.IsNullOrWhiteSpace(options.CertificateAuthorityPath))
            {
                if (options.Security == EmailSecurity.None)
                {
                    return ValidateOptionsResult.Fail("Email:CertificateAuthorityPath is set while Email:Security is None: without TLS no certificate is checked.");
                }

                if (!File.Exists(options.CertificateAuthorityPath))
                {
                    return ValidateOptionsResult.Fail("Email:CertificateAuthorityPath names a file that does not exist.");
                }
            }

            if (environment.IsDevelopment())
            {
                return ValidateOptionsResult.Success;
            }

            if (site.Scheme != "https")
            {
                return ValidateOptionsResult.Fail("Email:SiteUrl must use https outside Development.");
            }

            // The e-mails carry the activation codes, the sign-in to the mail server its password.
            if (options is { Security: EmailSecurity.None, UsesPickupDirectory: false, Host: { Length: > 0 } server } && !IsLocal(server))
            {
                return ValidateOptionsResult.Fail("Email:Security=None sends the activation codes and the mail server's password in the clear to another machine: use StartTls or SslOnConnect.");
            }

            return IsLocal(site.Host)
                ? ValidateOptionsResult.Fail("Email:SiteUrl names the local machine: set the public address of the site (links in e-mails would lead nowhere).")
                : ValidateOptionsResult.Success;
        }
    }

    /// <summary>
    /// The first administrator and the demo data: an address by the rule of every account (review R4-Z03); outside Development no demo data and no
    /// <c>.local</c> address (the default of a developer's machine).
    /// </summary>
    /// <param name="environment">The host environment.</param>
    internal sealed class SeedSettings(IHostEnvironment environment) : IValidateOptions<SeedOptions>
    {
        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, SeedOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (EmailAddress.Normalize(options.AdminEmail) is not { } address)
            {
                return ValidateOptionsResult.Fail("Seed:AdminEmail must be the e-mail address of the first administrator (they activate the account by e-mail): a plain address with Latin characters before the @.");
            }

            if (environment.IsDevelopment())
            {
                return ValidateOptionsResult.Success;
            }

            if (options.DemoData)
            {
                return ValidateOptionsResult.Fail("Seed:DemoData is on: demo organizations and accounts with a known password are for Development only.");
            }

            return address.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
                ? ValidateOptionsResult.Fail("Seed:AdminEmail is a .local address: set the real address of the first administrator (the activation code goes there).")
                : ValidateOptionsResult.Success;
        }
    }

    /// <summary>
    /// The processes of the cabinet: all of them are at least its servers and its authentication servers. A web process signs
    /// nobody in, so it needs an authentication server, and both leave the background work to a further process; a process that
    /// does everything issues the tokens itself and goes with no authentication server. The organizations' databases without roles of their own
    /// (<c>Organizations:SeparateRoles=false</c>: a PostgreSQL server where the cabinet creates no roles) are created, owned, migrated and served by the master's owner, so in
    /// every environment the check refuses what would fail later: the master's application role
    /// (<c>Database:SeparateRole</c>, on by default), which the start would have to create, and an administration account
    /// of its own (<c>ConnectionStrings:Administration</c>), which would own the databases it creates — PostgreSQL 15+
    /// lets only a database's owner create in its schema <c>public</c>, so the master's owner could not migrate them (and
    /// creating them for that owner would need the administration account to be a member of its role, which could then
    /// delete the platform's audit trail past its trigger).
    /// </summary>
    /// <param name="configuration">The configuration (the master's connection string and <c>Database:SeparateRole</c>,
    /// <c>ConnectionStrings:Administration</c>).</param>
    /// <param name="role">What this process does; everything when nobody says.</param>
    /// <param name="purpose">Why the host is built; to serve when nobody says.</param>
    internal sealed class OrganizationSettings(IConfiguration configuration, IProcessRole? role = null, StartPurpose? purpose = null) : IValidateOptions<OrganizationOptions>
    {
        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, OrganizationOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (FindProcessProblem(options) is { } problem)
            {
                return ValidateOptionsResult.Fail(problem);
            }

            if (options.SeparateRoles)
            {
                return ValidateOptionsResult.Success;
            }

            // The role the start would create (none without a password or a database in the owner's connection string).
            if (configuration.GetConnectionString("Database") is { Length: > 0 } owner
                && new MasterDatabase(owner, DatabaseOptions.Read(configuration)) is { SeparateRole: true } master)
            {
                return ValidateOptionsResult.Fail(
                    $"Organizations:SeparateRoles=false (a PostgreSQL server where the cabinet creates no roles) and the master database's application role {master.ApplicationRole} (Database:SeparateRole, on by default) do not go together: the start would have to create that role. Set Database:SeparateRole=false as well, or turn Organizations:SeparateRoles on (docs/DEPLOYMENT.md).");
            }

            return string.IsNullOrWhiteSpace(configuration.GetConnectionString("Administration"))
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail("Organizations:SeparateRoles=false runs every organization's database as the master's owner (ConnectionStrings:Database), so that account creates and owns them: remove ConnectionStrings:Administration, or turn Organizations:SeparateRoles on. A database the administration account created would be its own, and on PostgreSQL 15+ the master's owner could not migrate it (docs/DEPLOYMENT.md).");
        }

        /// <summary>
        /// Finds what is wrong with the numbers of the processes for the role of this one.
        /// </summary>
        /// <param name="options">The settings.</param>
        /// <returns>The refusal, or <see langword="null"/>.</returns>
        private string? FindProcessProblem(OrganizationOptions options)
        {
            var own = role?.Role ?? ProcessRole.All;
            if (own is ProcessRole.Web or ProcessRole.Auth && options.AuthServers is null)
            {
                return $"{ProcessRoles.SettingKey} is {own} while Organizations:AuthServers is not set: a web process signs nobody in and renews no token, so the cabinet needs an authentication server ({ProcessRoles.SettingKey}=Auth) beside it. Start one, set Organizations:AuthServers to their number (1) and Organizations:Processes to all the processes (3 with one web process, one authentication server and one worker), the same in each (docs/DEPLOYMENT.md).";
            }

            // An operator's command has no role of its own: it runs beside a split cabinet with the numbers of that cabinet.
            if (own == ProcessRole.All && options.AuthServers is not null && purpose is not { IsCommand: true })
            {
                return $"Organizations:AuthServers is set while {ProcessRoles.SettingKey} is All: a process that does everything signs people in itself. Remove Organizations:AuthServers, or give every process its role (Web, Auth, Worker).";
            }

            var processes = options.ProcessCount();
            var answering = options.Servers + (options.AuthServers ?? 0);
            if (processes < answering)
            {
                return $"Organizations:Processes is {processes} while Organizations:Servers and Organizations:AuthServers are {answering} together: it counts every process that opens the databases, the servers, the authentication servers and the workers. Remove it when every server does everything.";
            }

            return own != ProcessRole.All && processes == answering
                ? $"{ProcessRoles.SettingKey} is {own}, so other processes do the rest of the work: set Organizations:Processes to all of them (3 for one web process, one authentication server and one worker), Organizations:Servers to the web processes alone and Organizations:AuthServers to the authentication servers, the same in each."
                : null;
        }
    }

    /// <summary>
    /// The channel to PostgreSQL (audit finding DB-02): outside Development every connection string of a server on another
    /// machine verifies it (<see cref="DatabaseTransport"/>). The organizations' connections take the channel of the
    /// master's.
    /// </summary>
    /// <param name="configuration">The configuration (<c>ConnectionStrings:Database</c>, <c>Administration</c>,
    /// <c>Logs</c>).</param>
    /// <param name="environment">The host environment.</param>
    internal sealed class DatabaseSettings(IConfiguration configuration, IHostEnvironment environment) : IValidateOptions<DatabaseOptions>
    {
        /// <summary>
        /// The connection strings of the cabinet.
        /// </summary>
        private static readonly string[] Names = ["Database", "Administration", "Logs"];

        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, DatabaseOptions options)
        {
            if (environment.IsDevelopment())
            {
                return ValidateOptionsResult.Success;
            }

            var refusals = Names
                .Select(n => DatabaseTransport.RefusalOf($"ConnectionStrings:{n}", configuration.GetConnectionString(n)))
                .OfType<string>()
                .ToList();
            return refusals.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(refusals);
        }
    }

    /// <summary>
    /// The names the site answers to (audit OPS-09): outside Development <c>AllowedHosts</c> names them. Without them a request
    /// may name any host, and what is built from the host of a request — a redirect to https, the check of a live
    /// connection's origin — would follow it.
    /// </summary>
    /// <param name="environment">The host environment.</param>
    internal sealed class HostSettings(IHostEnvironment environment) : IValidateOptions<HostFilteringOptions>
    {
        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, HostFilteringOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            return environment.IsDevelopment() || (options.AllowedHosts.Count > 0 && !options.AllowedHosts.Any(static host => host.Trim() is "*" or "" or "[::]" or "0.0.0.0"))
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail("AllowedHosts must name the hosts of the site (odc.example.gov.ua; several with a semicolon), not every host (*).");
        }
    }

    /// <summary>
    /// The policy of HTTPS only: the browsers' preload list takes only a policy that covers the subdomains, so asking for the
    /// list without them is a mistake the operator learns of at the start, not from a refused submission.
    /// </summary>
    internal sealed class HstsSettings : IValidateOptions<HstsOptions>
    {
        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, HstsOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            return options.Preload && !options.IncludeSubDomains
                ? ValidateOptionsResult.Fail("Security:Hsts:Preload needs Security:Hsts:IncludeSubDomains: the preload list takes only a policy that covers the subdomains.")
                : ValidateOptionsResult.Success;
        }
    }

    /// <summary>
    /// The session lifetimes: positive, the absolute one not shorter than the idle one; outside Development not beyond what
    /// NIST SP 800-63B-4 allows two factors (AAL2: an hour without activity, 24 hours in all).
    /// </summary>
    /// <param name="environment">The host environment.</param>
    internal sealed class SessionSettings(IHostEnvironment environment) : IValidateOptions<SessionLifetimeOptions>
    {
        /// <summary>
        /// The longest idle timeout outside Development.
        /// </summary>
        private static readonly TimeSpan LongestIdle = TimeSpan.FromHours(1);

        /// <summary>
        /// The longest absolute lifetime outside Development.
        /// </summary>
        private static readonly TimeSpan LongestAbsolute = TimeSpan.FromHours(24);

        /// <summary>
        /// The longest a device counts as new to an account.
        /// </summary>
        private static readonly TimeSpan LongestFreshDevice = TimeSpan.FromDays(7);

        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, SessionLifetimeOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (options.IdleTimeout <= TimeSpan.Zero || options.AbsoluteLifetime < options.IdleTimeout)
            {
                return ValidateOptionsResult.Fail("Authentication:Session: IdleTimeout must be positive and AbsoluteLifetime at least as long.");
            }

            if (options.FreshDevicePeriod < TimeSpan.Zero || options.FreshDevicePeriod > LongestFreshDevice)
            {
                return ValidateOptionsResult.Fail("Authentication:Session: FreshDevicePeriod must be between 0 and 7 days.");
            }

            return environment.IsDevelopment() || (options.IdleTimeout <= LongestIdle && options.AbsoluteLifetime <= LongestAbsolute)
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail("Authentication:Session: outside Development IdleTimeout must be at most 1 hour and AbsoluteLifetime at most 24 hours (NIST SP 800-63B-4, AAL2).");
        }
    }

    /// <summary>
    /// The tokens: lifetimes that make sense, outside Development short ones (what is ended or taken away must reach every
    /// token soon). Several servers need one signing key in every environment: each would generate its own, and a token of
    /// one would be renewed by every other at each request. A key file must hold a key the tokens can be signed with, and on
    /// Unix nobody but its owner may read or write the private one (JWT-N2); a key in hardware takes the file's place and must
    /// sign once. An authentication server always has a configured key, since the web processes could not know one it generated;
    /// a web process has the public halves alone, and a private key given to it is refused. A worker has no key, so nothing is
    /// asked of it.
    /// </summary>
    /// <param name="environment">The host environment.</param>
    /// <param name="organizations">The number of the processes that issue tokens.</param>
    /// <param name="role">What this process does; everything when nobody says.</param>
    /// <param name="purpose">Why the host is built; to serve when nobody says.</param>
    internal sealed class JwtSettings(IHostEnvironment environment, IOptions<OrganizationOptions> organizations, IProcessRole? role = null, StartPurpose? purpose = null) : IValidateOptions<JwtOptions>
    {
        /// <summary>
        /// The longest access token outside Development.
        /// </summary>
        private static readonly TimeSpan LongestAccessToken = TimeSpan.FromMinutes(15);

        /// <summary>
        /// The longest clock skew outside Development.
        /// </summary>
        private static readonly TimeSpan LongestSkew = TimeSpan.FromMinutes(2);

        /// <summary>
        /// The longest reuse interval outside Development.
        /// </summary>
        private static readonly TimeSpan LongestReuse = TimeSpan.FromMinutes(1);

        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, JwtOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            var failures = new List<string>();
            if (options.AccessTokenLifetime <= TimeSpan.Zero || options.TwoFactorTokenLifetime <= TimeSpan.Zero || options.ClockSkew < TimeSpan.Zero || options.RefreshTokenReuseInterval < TimeSpan.Zero)
            {
                failures.Add("Authentication:Jwt: AccessTokenLifetime and TwoFactorTokenLifetime must be positive, ClockSkew and RefreshTokenReuseInterval not negative.");
            }

            if (!environment.IsDevelopment()
                && (options.AccessTokenLifetime > LongestAccessToken || options.ClockSkew > LongestSkew || options.RefreshTokenReuseInterval > LongestReuse))
            {
                failures.Add("Authentication:Jwt: outside Development AccessTokenLifetime must be at most 15 minutes, ClockSkew at most 2 minutes and RefreshTokenReuseInterval at most 1 minute.");
            }

            if (string.IsNullOrWhiteSpace(options.Issuer) || string.IsNullOrWhiteSpace(options.Audience) || options.SigningKeyLongestAge <= TimeSpan.Zero)
            {
                failures.Add("Authentication:Jwt: Issuer and Audience must not be empty and SigningKeyLongestAge must be positive.");
            }

            if (role is null or { IssuesTokens: true })
            {
                AddKeyProblems(options, failures);
            }
            else if (role.ServesRequests)
            {
                AddPublicKeyProblems(options, failures);
            }

            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }

        /// <summary>
        /// Checks the signing key of a process that issues tokens.
        /// </summary>
        /// <param name="options">The settings of the tokens.</param>
        /// <param name="failures">Takes what is wrong.</param>
        private void AddKeyProblems(JwtOptions options, List<string> failures)
        {
            if (JwtKeyFile.FindProblem(options, environment.ContentRootPath) is { } problem)
            {
                failures.Add(problem);
            }

            if (JwtHardwareKey.FindProblem(options) is { } hardwareProblem)
            {
                failures.Add(hardwareProblem);
            }

            if (!string.IsNullOrWhiteSpace(options.SigningKeyPath) || JwtHardwareKey.IsConfigured(options))
            {
                return;
            }

            if (role is { Role: ProcessRole.Auth })
            {
                failures.Add($"Authentication:Jwt:SigningKeyPath is not set while {ProcessRoles.SettingKey} is Auth: an authentication server signs with a configured key (a PEM file or a key in hardware), whose public half every web process gets in Authentication:Jwt:VerificationKeyPaths. They could not know a key it generated for itself (docs/DEPLOYMENT.md).");
            }
            else if (purpose is not { IsCommand: true } && organizations.Value.Issuers() > 1)
            {
                failures.Add("Authentication:Jwt:SigningKeyPath is not set while Organizations:Servers is above 1: give every server the same key file or the same key in hardware (docs/DEPLOYMENT.md), or each would sign with a key of its own that the others do not accept.");
            }
        }

        /// <summary>
        /// Checks the keys of a web process beside an authentication server: public ones to check the tokens with, and no key
        /// that signs.
        /// </summary>
        /// <param name="options">The settings of the tokens.</param>
        /// <param name="failures">Takes what is wrong.</param>
        private void AddPublicKeyProblems(JwtOptions options, List<string> failures)
        {
            if (!string.IsNullOrWhiteSpace(options.SigningKeyPath) || JwtHardwareKey.IsConfigured(options))
            {
                failures.Add($"Authentication:Jwt:SigningKeyPath or HardwareKey is set while {ProcessRoles.SettingKey} is Web: only the authentication server holds the key that signs the tokens. Remove it here and give this process the public half in Authentication:Jwt:VerificationKeyPaths (docs/DEPLOYMENT.md).");
            }

            if (options.VerificationKeyPaths.All(string.IsNullOrWhiteSpace))
            {
                failures.Add($"Authentication:Jwt:VerificationKeyPaths is empty while {ProcessRoles.SettingKey} is Web: name the PEM file with the public half of the authentication server's key, or no token would be accepted (docs/DEPLOYMENT.md).");
            }
            else if (JwtKeyFile.FindPublicOnlyProblem(options, environment.ContentRootPath) is { } problem)
            {
                failures.Add(problem);
            }
        }
    }

    /// <summary>
    /// The malware scanner of the uploads: a plain host name or address without a scheme or a port, and one of the two
    /// decisions about a file that was not scanned.
    /// </summary>
    internal sealed class AntivirusSettings : IValidateOptions<AntivirusOptions>
    {
        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, AntivirusOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (!Enum.IsDefined(options.WhenUnavailable))
            {
                return ValidateOptionsResult.Fail("Storage:Antivirus:WhenUnavailable must be Refuse or Accept.");
            }

            return options.IsConfigured && Uri.CheckHostName(options.Host.Trim()) == UriHostNameType.Unknown
                ? ValidateOptionsResult.Fail("Storage:Antivirus:Host must be the host name or address of clamd alone (its port belongs in Storage:Antivirus:Port); empty turns the scanning off.")
                : ValidateOptionsResult.Success;
        }
    }
}
