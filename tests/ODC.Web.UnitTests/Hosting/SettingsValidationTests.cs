using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ODC.Modules.Communication.Chats.Options;
using ODC.Modules.Communication.News.Discussion.Options;
using ODC.Modules.Communication.Tickets.Options;
using ODC.Modules.Documents.Documents.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Identity.Profile.Options;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.Platform.Shared.Email;
using ODC.Web.Composition;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The settings a server refuses to start with (outside Development), the rate limits from the configuration and the
/// role passwords sent as SCRAM verifiers.
/// </summary>
public sealed class SettingsValidationTests
{
    [Theory]
    [InlineData("Production", "https://odc.example.gov.ua", true)]
    [InlineData("Production", "https://localhost:7180", false)]
    [InlineData("Production", "https://127.0.0.1", false)]
    [InlineData("Production", "http://odc.example.gov.ua", false)]
    [InlineData("Production", "", false)]
    [InlineData("Production", "odc.example.gov.ua", false)]
    [InlineData("Staging", "https://localhost", false)]
    [InlineData("Development", "https://localhost:7180", true)]
    [InlineData("Development", "", false)]
    public void The_site_address_must_be_public_outside_development(string environment, string site, bool valid)
    {
        var result = new SettingsValidation.EmailSettings(Host(environment)).Validate(null, new EmailOptions { SiteUrl = site });

        Assert.Equal(valid, result.Succeeded);
    }

    [Theory]
    [InlineData("", UnscannedUploads.Refuse, true)]
    [InlineData("localhost", UnscannedUploads.Refuse, true)]
    [InlineData("10.0.0.5", UnscannedUploads.Accept, true)]
    [InlineData("::1", UnscannedUploads.Refuse, true)]
    [InlineData("clamd.internal", UnscannedUploads.Refuse, true)]
    [InlineData("clamd.internal:3310", UnscannedUploads.Refuse, false)]
    [InlineData("tcp://clamd.internal", UnscannedUploads.Refuse, false)]
    [InlineData("localhost", (UnscannedUploads)7, false)]
    public void The_malware_scanner_is_named_by_its_host_alone(string host, UnscannedUploads decision, bool valid)
    {
        var result = new SettingsValidation.AntivirusSettings().Validate(null, new AntivirusOptions { Host = host, WhenUnavailable = decision });

        Assert.Equal(valid, result.Succeeded);
    }

    [Theory]
    [InlineData("Production", "smtp.example.gov.ua", EmailSecurity.None, false)]
    [InlineData("Production", "smtp.example.gov.ua", EmailSecurity.StartTls, true)]
    [InlineData("Production", "localhost", EmailSecurity.None, true)]
    [InlineData("Production", "127.0.0.1", EmailSecurity.None, true)]
    [InlineData("Production", null, EmailSecurity.None, true)]
    [InlineData("Development", "smtp.example.gov.ua", EmailSecurity.None, true)]
    public void E_mails_leave_the_machine_only_over_tls_outside_development(string environment, string? server, EmailSecurity security, bool valid)
    {
        var result = new SettingsValidation.EmailSettings(Host(environment)).Validate(null, new EmailOptions { SiteUrl = "https://odc.example.gov.ua", Host = server, Security = security });

        Assert.Equal(valid, result.Succeeded);
    }

    [Theory]
    [InlineData(EmailSecurity.StartTls, true, true)]
    [InlineData(EmailSecurity.SslOnConnect, true, true)]
    [InlineData(EmailSecurity.None, true, false)]
    [InlineData(EmailSecurity.StartTls, false, false)]
    public void An_authority_of_the_mail_server_needs_tls_and_its_file(EmailSecurity security, bool exists, bool valid)
    {
        var folder = Directory.CreateTempSubdirectory("odc-mail-");
        try
        {
            var path = Path.Combine(folder.FullName, "ca.crt");
            if (exists)
            {
                File.WriteAllText(path, "authority");
            }

            var options = new EmailOptions { SiteUrl = "https://odc.example.gov.ua", Host = "localhost", Security = security, CertificateAuthorityPath = path };

            Assert.Equal(valid, new SettingsValidation.EmailSettings(Host("Production")).Validate(null, options).Succeeded);
            Assert.Equal(valid, new SettingsValidation.EmailSettings(Host("Development")).Validate(null, options).Succeeded);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("Production", "Host=db.example.gov.ua;Database=odc;Username=odc", false)]
    [InlineData("Production", "Host=db.example.gov.ua;Database=odc;Username=odc;SSL Mode=Require", false)]
    [InlineData("Production", "Host=db.example.gov.ua;Database=odc;Username=odc;SSL Mode=VerifyCA", false)]
    [InlineData("Production", "Host=db.example.gov.ua;Database=odc;Username=odc;SSL Mode=VerifyFull", true)]
    [InlineData("Production", "Host=localhost,db.example.gov.ua;Database=odc;Username=odc", false)]
    [InlineData("Production", "Host=10.0.0.5:5433;Database=odc;Username=odc", false)]
    [InlineData("Production", "Host=localhost;Database=odc;Username=odc", true)]
    [InlineData("Production", "Host=127.0.0.1:5433;Database=odc;Username=odc", true)]
    [InlineData("Production", "Host=[::1]:5433;Database=odc;Username=odc", true)]
    [InlineData("Production", "Host=::1;Database=odc;Username=odc", true)]
    [InlineData("Production", "Host=/var/run/postgresql;Database=odc;Username=odc", true)]
    [InlineData("Development", "Host=db.example.gov.ua;Database=odc;Username=odc", true)]
    public void PostgreSQL_on_another_machine_is_verified_outside_development(string environment, string connectionString, bool valid)
    {
        // Audit finding DB-02: every connection string of the cabinet, and the message names the setting, never its text.
        foreach (var name in (string[])["Database", "Administration", "Logs"])
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [$"ConnectionStrings:{name}"] = connectionString + ";Password=not-shown" }).Build();

            var result = new SettingsValidation.DatabaseSettings(configuration, Host(environment)).Validate(null, new DatabaseOptions());

            Assert.Equal(valid, result.Succeeded);
            if (!valid)
            {
                Assert.Contains($"ConnectionStrings:{name}", result.FailureMessage, StringComparison.Ordinal);
                Assert.DoesNotContain("not-shown", result.FailureMessage, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void The_site_address_is_bounded_like_the_statement_that_names_it()
    {
        // Review R2-X04: the token of the statement about a taxpayer number carries the address.
        var validator = new SettingsValidation.EmailSettings(Host("Development"));
        const string site = "https://odc.example.gov.ua/";
        var longest = site + new string('a', EmailOptions.SiteUrlMaxLength - site.Length);

        Assert.True(validator.Validate(null, new EmailOptions { SiteUrl = longest }).Succeeded);
        Assert.False(validator.Validate(null, new EmailOptions { SiteUrl = longest + "a" }).Succeeded);
    }

    [Theory]
    [InlineData("Production", "admin@odc.example.gov.ua", false, true)]
    [InlineData("Production", "admin@odc.local", false, false)]
    [InlineData("Production", "admin@odc.example.gov.ua", true, false)]
    [InlineData("Production", "", false, false)]
    [InlineData("Production", "Admin <admin@example.org>", false, false)]
    [InlineData("Development", "admin@odc.local", true, true)]
    [InlineData("Development", "not an address", false, false)]
    public void The_first_administrator_needs_a_real_address_and_demo_data_stays_in_development(string environment, string email, bool demoData, bool valid)
    {
        var result = new SettingsValidation.SeedSettings(Host(environment)).Validate(null, new SeedOptions { AdminEmail = email, DemoData = demoData });

        Assert.Equal(valid, result.Succeeded);
    }

    [Theory]
    [InlineData("адмін@example.com", false)]
    [InlineData("Admin <admin@example.com>", false)]
    [InlineData("admin@exa_mple.com", false)]
    [InlineData("admin@пошта.укр", true)]
    [InlineData(" Admin@Example.com ", true)]
    public void The_first_administrators_address_follows_the_rule_of_every_account(string email, bool valid)
    {
        // Review R4-Z03: the check took an address the accounts cannot keep, so the first start created an account nobody
        // could activate.
        var result = new SettingsValidation.SeedSettings(Host("Production")).Validate(null, new SeedOptions { AdminEmail = email, DemoData = false });

        Assert.Equal(valid, result.Succeeded);
        Assert.Equal(!valid, result.FailureMessage?.Contains("Seed:AdminEmail", StringComparison.Ordinal) ?? false);
    }

    [Theory]
    [InlineData("КОД <no-reply@example.gov.ua>", false)]
    [InlineData("КОД", false)]
    [InlineData("кабінет@example.gov.ua", false)]
    [InlineData("a@example.gov.ua, b@example.gov.ua", false)]
    [InlineData("No-Reply@example.gov.ua", true)]
    [InlineData("no-reply@пошта.укр", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    public void A_sender_address_with_a_name_stops_the_start_and_names_the_setting_for_the_name(string? from, bool valid)
    {
        // Review R4-X06: such a setting let the start pass and then killed every e-mail of the queue. In every
        // environment; the message does not repeat the value.
        foreach (var environment in new[] { "Production", "Development" })
        {
            var result = new SettingsValidation.EmailSettings(Host(environment)).Validate(null, new EmailOptions { SiteUrl = "https://odc.example.com", FromAddress = from });

            Assert.Equal(valid, result.Succeeded);
            if (!valid)
            {
                Assert.Contains("Email:FromAddress", result.FailureMessage, StringComparison.Ordinal);
                Assert.Contains("Email:FromName", result.FailureMessage, StringComparison.Ordinal);
                Assert.DoesNotContain(from!, result.FailureMessage, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData("Production", "odc.example.com", true)]
    [InlineData("Production", "odc.example.com;*", false)]
    [InlineData("Production", "*", false)]
    [InlineData("Production", "", false)]
    [InlineData("Development", "*", true)]
    public void The_hosts_of_the_site_are_named_outside_development(string environment, string hosts, bool valid)
    {
        // Audit OPS-09.
        var result = new SettingsValidation.HostSettings(Host(environment)).Validate(null, new HostFilteringOptions { AllowedHosts = [.. hosts.Split(';')] });

        Assert.Equal(valid, result.Succeeded);
        Assert.Equal(!valid, result.FailureMessage?.Contains("AllowedHosts", StringComparison.Ordinal) ?? false);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public void The_preload_list_is_asked_for_only_with_the_subdomains(bool subdomains, bool preload, bool valid)
    {
        var result = new SettingsValidation.HstsSettings().Validate(null, new HstsOptions { IncludeSubDomains = subdomains, Preload = preload });

        Assert.Equal(valid, result.Succeeded);
        Assert.Equal(!valid, result.FailureMessage?.Contains("Security:Hsts:Preload", StringComparison.Ordinal) ?? false);
    }

    [Fact]
    public void Session_lifetimes_must_make_sense()
    {
        foreach (var environment in new[] { "Production", "Development" })
        {
            var validator = new SettingsValidation.SessionSettings(Host(environment));

            Assert.True(validator.Validate(null, new SessionLifetimeOptions()).Succeeded);
            Assert.False(validator.Validate(null, new SessionLifetimeOptions { IdleTimeout = TimeSpan.Zero }).Succeeded);
            Assert.False(validator.Validate(null, new SessionLifetimeOptions { IdleTimeout = TimeSpan.FromHours(1), AbsoluteLifetime = TimeSpan.FromMinutes(30) }).Succeeded);

            // Zero turns the protection of the earlier sign-ins off; a week at most.
            Assert.True(validator.Validate(null, new SessionLifetimeOptions { FreshDevicePeriod = TimeSpan.Zero }).Succeeded);
            Assert.False(validator.Validate(null, new SessionLifetimeOptions { FreshDevicePeriod = TimeSpan.FromHours(-1) }).Succeeded);
            Assert.False(validator.Validate(null, new SessionLifetimeOptions { FreshDevicePeriod = TimeSpan.FromDays(8) }).Succeeded);

            // Outside Development never longer than two factors allow (JWT-10).
            var local = environment == "Development";
            Assert.Equal(local, validator.Validate(null, new SessionLifetimeOptions { IdleTimeout = TimeSpan.FromHours(2) }).Succeeded);
            Assert.Equal(local, validator.Validate(null, new SessionLifetimeOptions { AbsoluteLifetime = TimeSpan.FromHours(25) }).Succeeded);
        }
    }

    [Fact]
    public void Tokens_are_short_lived_outside_development()
    {
        var one = Options.Create(new OrganizationOptions());
        var production = new SettingsValidation.JwtSettings(Host("Production"), one);
        var development = new SettingsValidation.JwtSettings(Host("Development"), one);

        Assert.True(production.Validate(null, new JwtOptions()).Succeeded);
        foreach (var loose in new[]
        {
            new JwtOptions { AccessTokenLifetime = TimeSpan.FromMinutes(16) },
            new JwtOptions { ClockSkew = TimeSpan.FromMinutes(3) },
            new JwtOptions { RefreshTokenReuseInterval = TimeSpan.FromSeconds(61) },
        })
        {
            Assert.False(production.Validate(null, loose).Succeeded);
            Assert.True(development.Validate(null, loose).Succeeded);
        }

        Assert.False(development.Validate(null, new JwtOptions { AccessTokenLifetime = TimeSpan.Zero }).Succeeded);
        Assert.False(development.Validate(null, new JwtOptions { RefreshTokenReuseInterval = TimeSpan.FromSeconds(-1) }).Succeeded);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public void Several_servers_share_one_signing_key(string environment)
    {
        var several = new SettingsValidation.JwtSettings(Host(environment), Options.Create(new OrganizationOptions { Servers = 2 }));

        Assert.Contains("Authentication:Jwt:SigningKeyPath", several.Validate(null, new JwtOptions()).FailureMessage, StringComparison.Ordinal);
        Assert.True(several.Validate(null, new JwtOptions { SigningKeyPath = "/etc/odc/jwt.pem" }).Succeeded);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_key_in_hardware_takes_the_place_of_the_file(int servers)
    {
        SoftwareKeyStore.SkipWithoutSupport();
        using var store = new SoftwareKeyStore();
        var validator = new SettingsValidation.JwtSettings(Host("Production"), Options.Create(new OrganizationOptions { Servers = servers }));

        Assert.True(validator.Validate(null, new JwtOptions { HardwareKey = store.Create("P-256") }).Succeeded);
        Assert.Contains(SoftwareKeyStore.Provider, validator.Validate(null, new JwtOptions { HardwareKey = store.Missing() }).FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("pkcs11", "pkcs11:object=jwt", "/etc/odc/jwt.pem")]
    [InlineData("pkcs11", "", null)]
    [InlineData(" ", "pkcs11:object=jwt", null)]
    [InlineData("pkcs11", "pkcs11:object=jwt?pin-value=246813", null)]
    public void Two_signing_keys_or_half_of_one_stop_the_start(string provider, string key, string? file)
    {
        var several = new SettingsValidation.JwtSettings(Host("Development"), Options.Create(new OrganizationOptions { Servers = 2 }));
        var options = new JwtOptions { SigningKeyPath = file, HardwareKey = new JwtHardwareKeyOptions { Provider = provider, Key = key } };

        var problem = Assert.Single(several.Validate(null, options).Failures!);

        Assert.Contains("Authentication:Jwt:HardwareKey", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("246813", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_the_tokens_cannot_be_signed_with_stops_the_start()
    {
        using var folder = new TemporaryFolder();
        var validator = new SettingsValidation.JwtSettings(Host("Production"), Options.Create(new OrganizationOptions()));
        var path = Path.Combine(folder.Path, "jwt.pem");

        using (var p256 = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            WriteKey(p256.ExportPkcs8PrivateKeyPem());
        }

        Assert.True(validator.Validate(null, new JwtOptions { SigningKeyPath = path, VerificationKeyPaths = [path] }).Succeeded);

#pragma warning disable CA5385, S4426 // A weak key on purpose: it must be refused.
        using (var weak = RSA.Create(1024))
#pragma warning restore CA5385, S4426
        {
            WriteKey(weak.ExportPkcs8PrivateKeyPem());
        }

        Assert.Contains("2048", validator.Validate(null, new JwtOptions { SigningKeyPath = path }).FailureMessage, StringComparison.Ordinal);
        Assert.Contains("VerificationKeyPaths", validator.Validate(null, new JwtOptions { VerificationKeyPaths = [path] }).FailureMessage, StringComparison.Ordinal);

        WriteKey("no key");
        Assert.Contains("SigningKeyPath", validator.Validate(null, new JwtOptions { SigningKeyPath = path }).FailureMessage, StringComparison.Ordinal);

        Assert.False(validator.Validate(null, new JwtOptions { Issuer = " " }).Succeeded);
        Assert.False(validator.Validate(null, new JwtOptions { Audience = string.Empty }).Succeeded);
        Assert.False(validator.Validate(null, new JwtOptions { SigningKeyLongestAge = TimeSpan.Zero }).Succeeded);

        void WriteKey(string pem)
        {
            File.WriteAllText(path, pem);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
    }

    [Theory]
    [InlineData(UnixFileMode.None, false, true)]
    [InlineData(UnixFileMode.GroupRead | UnixFileMode.OtherRead, false, true)]
    [InlineData(UnixFileMode.GroupWrite, false, false)]
    [InlineData(UnixFileMode.OtherWrite, false, false)]
    [InlineData(UnixFileMode.None, true, true)]
    [InlineData(UnixFileMode.GroupRead, true, false)]
    [InlineData(UnixFileMode.OtherRead, true, false)]
    public void A_verification_key_others_may_replace_stops_the_start(UnixFileMode others, bool withPrivateKey, bool starts)
    {
        // Review R1-C04: whoever writes the file has the cabinet accept their own tokens; a public key may be read by all.
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no Unix file modes.");
            return;
        }

        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "former.pem");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        File.WriteAllText(path, withPrivateKey ? key.ExportPkcs8PrivateKeyPem() : key.ExportSubjectPublicKeyInfoPem());
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | others);
        var validator = new SettingsValidation.JwtSettings(Host("Production"), Options.Create(new OrganizationOptions()));

        var result = validator.Validate(null, new JwtOptions { VerificationKeyPaths = [path] });

        Assert.Equal(starts, result.Succeeded);
        if (!starts)
        {
            var problem = Assert.Single(result.Failures!);
            Assert.Contains("Authentication:Jwt:VerificationKeyPaths", problem, StringComparison.Ordinal);
            Assert.Contains(path, problem, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(1000u, 1000u, true)]
    [InlineData(0u, 1000u, true)]
    [InlineData(1001u, 1000u, false)]
    [InlineData(1001u, 0u, false)]
    [InlineData(null, 1000u, true)]
    [InlineData(1001u, null, true)]
    public void A_verification_key_belongs_to_the_service_or_root(uint? owner, uint? account, bool accepted)
    {
        var problem = JwtKeyFile.DescribeExposure("/etc/odc/former.pem", UnixFileMode.UserRead | UnixFileMode.OtherRead, owner, account, holdsPrivateKey: false);

        Assert.Equal(accepted, problem is null);
        Assert.Contains("/etc/odc/former.pem", problem ?? "/etc/odc/former.pem", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(UnixFileMode.None, true)]
    [InlineData(UnixFileMode.GroupRead, false)]
    [InlineData(UnixFileMode.GroupWrite, false)]
    [InlineData(UnixFileMode.OtherRead, false)]
    [InlineData(UnixFileMode.OtherWrite, false)]
    public void A_signing_key_others_may_read_or_write_stops_the_start(UnixFileMode others, bool valid)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("The modes of files are checked on Unix only.");
            return;
        }

        using var folder = new TemporaryFolder();
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var path = Path.Combine(folder.Path, "jwt.pem");
        File.WriteAllText(path, key.ExportPkcs8PrivateKeyPem());
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | others);

        foreach (var environment in new[] { "Production", "Development" })
        {
            var validator = new SettingsValidation.JwtSettings(Host(environment), Options.Create(new OrganizationOptions()));
            Assert.Equal(valid, validator.Validate(null, new JwtOptions { SigningKeyPath = path }).Succeeded);
        }
    }

    [Fact]
    public void Outside_development_revocation_is_checked_and_no_ca_is_trusted_besides_the_trust_list()
    {
        var production = new SigningSettings(Host("Production"));
        var development = new SigningSettings(Host("Development"));
        var loose = new SigningOptions { CheckRevocation = false, AdditionalTrustAnchors = ["test-ca.pem"] };

        Assert.True(production.Validate(null, new SigningOptions { AdditionalTrustAnchors = [" "] }).Succeeded);
        Assert.True(development.Validate(null, loose).Succeeded);
        Assert.Contains("Signing:CheckRevocation", production.Validate(null, new SigningOptions { CheckRevocation = false }).FailureMessage, StringComparison.Ordinal);
        Assert.Contains("Signing:AdditionalTrustAnchors", production.Validate(null, new SigningOptions { AdditionalTrustAnchors = ["test-ca.pem"] }).FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wrong_settings_stop_the_start_before_anything_runs_and_each_is_named()
    {
        await using var provider = Validating(new()
        {
            ["Email:SiteUrl"] = "https://localhost:7180",
            ["Seed:AdminEmail"] = "admin@odc.local",
        });

        var failure = await Assert.ThrowsAsync<AggregateException>(() => provider.ValidateSettingsAsync(TestContext.Current.CancellationToken));

        var messages = failure.InnerExceptions.Select(static e => Assert.IsType<OptionsValidationException>(e).Message).ToList();
        Assert.Equal(2, messages.Count);
        Assert.Contains(messages, static m => m.Contains("Email:SiteUrl names the local machine", StringComparison.Ordinal));
        Assert.Contains(messages, static m => m.Contains("Seed:AdminEmail is a .local address", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_setting_that_cannot_be_read_stops_the_start_and_is_named()
    {
        await using var provider = Validating(new()
        {
            ["Email:SiteUrl"] = "https://odc.example.com",
            ["Seed:AdminEmail"] = "admin@example.com",
            ["Authentication:Session:IdleTimeout"] = "not a time",
        });

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.ValidateSettingsAsync(TestContext.Current.CancellationToken));

        Assert.Contains("Authentication:Session:IdleTimeout", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_places_of_the_images_keep_their_ranges()
    {
        // Review R4-C01: they bound the memory of the uploads.
        var services = new ServiceCollection();
        services.Configure<ImageProcessingOptions>(static options =>
        {
            options.Concurrent = 257;
            options.WaitingPerPerson = -1;
        });
        services.AddSettingsValidation();
        using var provider = services.BuildServiceProvider();

        var failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<ImageProcessingOptions>>().Value);

        Assert.Equal(2, failure.Failures.Count());
    }

    [Fact]
    public async Task Right_settings_pass()
    {
        await using var provider = Validating(new()
        {
            ["Email:SiteUrl"] = "https://odc.example.com",
            ["Seed:AdminEmail"] = "admin@example.com",
        });

        await provider.ValidateSettingsAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_rate_limits_come_from_the_configuration_and_keep_their_ranges()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimits:Api"] = "1000", ["RateLimits:Account"] = "0" })
            .Build();
        var services = new ServiceCollection();
        services.AddOptions<RateLimitOptions>().Bind(configuration.GetSection(RateLimitOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        await using var provider = services.BuildServiceProvider();

        var failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<RateLimitOptions>>().Value);

        Assert.Contains(failure.Failures, static message => message.Contains(nameof(RateLimitOptions.Account), StringComparison.Ordinal));
        Assert.Equal(400, new RateLimitOptions().Api);
    }

    [Fact]
    public async Task The_rate_limits_of_the_modules_share_the_section_and_keep_their_ranges()
    {
        var names = RateLimitNames().ToList();
        Assert.Equal(names.Distinct(StringComparer.OrdinalIgnoreCase), names);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(names.ToDictionary(static name => $"{RateLimitOptions.SectionName}:{name}", static string? (_) => "0"))
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        foreach (var module in ApplicationModules.All)
        {
            module.AddServices(services);
        }

        await using var provider = services.BuildServiceProvider();

        AssertRefused<ChatRateLimitOptions>(provider);
        AssertRefused<DiscussionRateLimitOptions>(provider);
        AssertRefused<TicketRateLimitOptions>(provider);
        AssertRefused<DocumentRateLimitOptions>(provider);
        AssertRefused<SigningRateLimitOptions>(provider);
        AssertRefused<ProfileRateLimitOptions>(provider);
    }

    [Theory]
    [InlineData(nameof(DocumentRateLimitOptions.DocumentSubmissions))]
    [InlineData(nameof(DocumentRateLimitOptions.Submissions))]
    [InlineData(nameof(DocumentRateLimitOptions.SubmissionsPerDay))]
    [InlineData(nameof(DocumentRateLimitOptions.SignatureRequests))]
    [InlineData(nameof(DocumentRateLimitOptions.SignatureRequestsPerDay))]
    public async Task Every_limit_of_sending_documents_keeps_its_own_range(string name)
    {
        // Review R4-C04: the test above sets every limit to nothing at once, so one without a range would go unnoticed.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new KeyValuePair<string, string?>($"{RateLimitOptions.SectionName}:{name}", "0")])
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        foreach (var module in ApplicationModules.All)
        {
            module.AddServices(services);
        }

        await using var provider = services.BuildServiceProvider();

        AssertRefused<DocumentRateLimitOptions>(provider);
    }

    [Fact]
    public void The_end_to_end_server_raises_the_limit_of_the_account_forms_by_settings_the_host_takes()
    {
        // Review R7-A02: every spec signs in from one address, so the limit of the account forms answered 429 to a fast
        // run. The script names the settings by hand: a misspelt one would be ignored and the limit stay as it is.
        var script = File.ReadAllText(Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "ODC.Client", "scripts", "e2e-server.mjs"));
        var settings = script.Split('\n')
            .Select(static line => line.Trim().TrimEnd(','))
            .Where(static line => line.StartsWith($"{RateLimitOptions.SectionName}__", StringComparison.Ordinal))
            .Select(static line => line.Split(':', 2))
            .ToDictionary(static pair => pair[0].Replace("__", ":", StringComparison.Ordinal), static string? (pair) => pair[1].Trim().Trim('"'));
        var known = RateLimitNames().ToHashSet(StringComparer.Ordinal);
        Assert.All(settings.Keys, key => Assert.Contains(key.Split(':')[1], known));

        var limits = new RateLimitOptions();
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build().GetSection(RateLimitOptions.SectionName).Bind(limits);

        Assert.True(limits.Account >= 600, $"The end-to-end server admits {limits.Account} requests of the account forms a minute.");
        Assert.True(limits.AnonymousAccount >= 600, $"The end-to-end server admits {limits.AnonymousAccount} requests of a step of the sign-in a minute.");
        Validator.ValidateObject(limits, new ValidationContext(limits), validateAllProperties: true);
    }

    [Fact]
    public async Task The_pool_of_the_master_database_is_limited_and_keeps_its_range()
    {
        await using var provider = Validating(new()
        {
            ["Email:SiteUrl"] = "https://odc.example.com",
            ["Seed:AdminEmail"] = "admin@example.com",
            ["Database:MaxPoolSize"] = "1000",
        });

        var failure = await Assert.ThrowsAsync<OptionsValidationException>(() => provider.ValidateSettingsAsync(TestContext.Current.CancellationToken));

        Assert.Contains(failure.Failures, static message => message.Contains(nameof(DatabaseOptions.MaxPoolSize), StringComparison.Ordinal));
        Assert.Equal(30, new DatabaseOptions().MaxPoolSize);
    }

    [Fact]
    public void The_master_and_the_log_get_their_pools_whatever_the_connection_string_says()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:MaxPoolSize"] = "40",
            ["Database:LogsMaxPoolSize"] = "nonsense",
        }).Build();

        var pools = DatabaseOptions.Read(configuration);
        var master = DatabaseOptions.Pooled("Host=db;Database=odc;Maximum Pool Size=100;Minimum Pool Size=50", pools.MaxPoolSize);

        Assert.Equal((40, DatabaseOptions.DefaultLogsMaxPoolSize), (pools.MaxPoolSize, pools.LogsMaxPoolSize));
        var parsed = new Npgsql.NpgsqlConnectionStringBuilder(master);
        Assert.Equal((40, 40), (parsed.MaxPoolSize, parsed.MinPoolSize));

        // The same text and limit always give the same connection string, so its users share one pool.
        Assert.Equal(master, DatabaseOptions.Pooled("Host=db;Database=odc;Maximum Pool Size=100;Minimum Pool Size=50", pools.MaxPoolSize));
        Assert.Equal(30, DatabaseOptions.Read(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Database:MaxPoolSize"] = "0" }).Build()).MaxPoolSize);
    }

    [Fact]
    public void Every_kind_of_pool_has_a_name_of_its_own()
    {
        // Npgsql tags the metrics of a pool with its application name: under one name the log's and the master's were one.
        static string Name(string connectionString, string? suffix) => new Npgsql.NpgsqlConnectionStringBuilder(DatabaseOptions.Pooled(connectionString, 5, suffix)).ApplicationName!;

        Assert.Equal("odc", Name("Host=db;Database=odc", null));
        Assert.Equal("odc-log", Name("Host=db;Database=odc", DatabaseOptions.LogSuffix));
        Assert.Equal("cabinet-log", Name("Host=db;Database=odc;Application Name=cabinet", DatabaseOptions.LogSuffix));
        Assert.Equal("odc-org", DatabaseOptions.NameOf(null, DatabaseOptions.OrganizationSuffix));
    }

    [Fact]
    public void The_connections_of_every_server_follow_the_documented_formula()
    {
        var organizations = new OrganizationOptions { MaxPoolSize = 10, Servers = 2, MigrationParallelism = 4 };
        var pools = new DatabaseOptions { MaxPoolSize = 30, LogsMaxPoolSize = 2 };

        // One server: the master's pool, the log's own pool (on this server) and one pool per organization.
        Assert.Equal(30 + 2 + (5 * 10), pools.ConnectionsOfOneServer(5, organizations, logsOnThisServer: true));
        Assert.Equal(30 + (5 * 10), pools.ConnectionsOfOneServer(5, organizations, logsOnThisServer: false));

        // One operator command (reviews R5-V09, R5-Y05): two of the master's, the log's pool, one per organization, three
        // outside the pools (its work, the trail's lock and the organization's lifecycle lock).
        Assert.Equal(2 + 2 + 5 + 3, pools.ConnectionsOfOperatorCommand(5, logsOnThisServer: true));
        Assert.Equal(2 + 5 + 3, pools.ConnectionsOfOperatorCommand(5, logsOnThisServer: false));

        // A start: its lock, and per organization prepared at once its lifecycle lock, the administration account and a
        // role's sign-in check (review R5-Y05).
        Assert.Equal(1 + (3 * 4), DatabaseOptions.ConnectionsOfStart(4));

        // Every server with its work outside the pools (four lifecycle locks — the background round, a deletion a request
        // finishes, another request and its lock of the suspensions —, the trail's lock and two of work), one operator
        // command and one start.
        Assert.Equal(7, DatabaseOptions.WorkConnectionsPerServer);
        Assert.Equal((2 * (82 + 7)) + 12 + 13, pools.ConnectionsOfAllServers(5, organizations, logsOnThisServer: true));

        // A worker beside the two servers has the pools of a server.
        organizations.Processes = 3;
        Assert.Equal((3 * (82 + 7)) + 12 + 13, pools.ConnectionsOfAllServers(5, organizations, logsOnThisServer: true));
    }

    [Theory]
    [InlineData(true, "true", null, true)]
    [InlineData(true, "true", "Host=db;Database=postgres;Username=odc_admin;Password=a", true)]
    [InlineData(false, "false", null, true)]
    [InlineData(false, "true", null, false)]
    [InlineData(false, "false", "Host=db;Database=postgres;Username=odc_admin;Password=a", false)]
    public void Organizations_without_roles_of_their_own_need_the_masters_owner_for_everything(bool separateRoles, string masterRole, string? administration, bool valid)
    {
        // Review R2-X03: the start would have to create the master's application role, and a database the administration
        // account created would be its own, which the master's owner could not migrate on PostgreSQL 15+.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = "Host=db;Database=odc;Username=odc;Password=owner-secret",
            ["ConnectionStrings:Administration"] = administration,
            ["Database:SeparateRole"] = masterRole,
        }).Build();

        var result = new SettingsValidation.OrganizationSettings(configuration).Validate(null, new OrganizationOptions { SeparateRoles = separateRoles });

        Assert.Equal(valid, result.Succeeded);
        if (!valid)
        {
            Assert.Contains("Organizations:SeparateRoles=false", result.FailureMessage, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(ProcessRole.All, 1, null, null, true)]
    [InlineData(ProcessRole.All, 3, null, null, true)]
    [InlineData(ProcessRole.All, 1, null, 2, true)]
    [InlineData(ProcessRole.All, 3, null, 2, false)]
    [InlineData(ProcessRole.Web, 1, 1, null, false)]
    [InlineData(ProcessRole.Web, 1, 1, 2, false)]
    [InlineData(ProcessRole.Web, 1, 1, 3, true)]
    [InlineData(ProcessRole.Web, 2, 2, 3, false)]
    [InlineData(ProcessRole.Auth, 1, 1, 2, false)]
    [InlineData(ProcessRole.Auth, 2, 1, 4, true)]
    [InlineData(ProcessRole.Worker, 1, 1, 2, false)]
    [InlineData(ProcessRole.Worker, 1, 1, 3, true)]
    [InlineData(ProcessRole.Worker, 2, null, 2, false)]
    [InlineData(ProcessRole.Worker, 2, null, 3, true)]
    public void The_processes_of_a_cabinet_are_its_servers_its_authentication_servers_and_its_workers(ProcessRole role, int servers, int? authServers, int? processes, bool valid)
    {
        var validator = new SettingsValidation.OrganizationSettings(new ConfigurationBuilder().Build(), new CurrentProcessRole(role));

        var result = validator.Validate(null, new OrganizationOptions { Servers = servers, AuthServers = authServers, Processes = processes });

        Assert.Equal(valid, result.Succeeded);
        if (!valid)
        {
            Assert.Contains("Organizations:Processes", result.FailureMessage, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(ProcessRole.Web)]
    [InlineData(ProcessRole.Auth)]
    public void A_cabinet_split_without_an_authentication_server_does_not_start(ProcessRole role)
    {
        var validator = new SettingsValidation.OrganizationSettings(new ConfigurationBuilder().Build(), new CurrentProcessRole(role));

        var result = validator.Validate(null, new OrganizationOptions { Servers = 1, Processes = 3 });

        Assert.Contains("Organizations:AuthServers", result.FailureMessage, StringComparison.Ordinal);
        Assert.Contains("Hosting:Role=Auth", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void A_process_that_does_everything_has_no_authentication_server_but_an_operators_command_runs_beside_one(bool isCommand, bool valid)
    {
        var validator = new SettingsValidation.OrganizationSettings(new ConfigurationBuilder().Build(), new CurrentProcessRole(ProcessRole.All), new StartPurpose(isCommand));

        Assert.Equal(valid, validator.Validate(null, new OrganizationOptions { Servers = 2, AuthServers = 1, Processes = 4 }).Succeeded);

        // Numbers that contradict each other are refused for a command too: it opens as many connections as they allow.
        Assert.False(validator.Validate(null, new OrganizationOptions { Servers = 2, AuthServers = 1, Processes = 2 }).Succeeded);
    }

    [Theory]
    [InlineData(ProcessRole.Worker, 1, true)]
    [InlineData(ProcessRole.Web, 1, false)]
    [InlineData(ProcessRole.Auth, 1, false)]
    [InlineData(ProcessRole.All, 1, true)]
    [InlineData(ProcessRole.All, 2, false)]
    public void Without_a_configured_key_only_a_worker_and_a_single_server_that_does_everything_start(ProcessRole role, int servers, bool valid)
    {
        var validator = new SettingsValidation.JwtSettings(Host("Production"), Options.Create(new OrganizationOptions { Servers = servers }), new CurrentProcessRole(role));

        Assert.Equal(valid, validator.Validate(null, new JwtOptions()).Succeeded);
    }

    [Fact]
    public void An_operators_command_needs_no_common_key_but_a_broken_one_still_stops_it()
    {
        // The stack's "migrate" container exited with 2 as soon as the cabinet had two servers: it has no key and needs none.
        using var folder = new TemporaryFolder();
        var broken = Path.Combine(folder.Path, "jwt.pem");
        File.WriteAllText(broken, "no key");
        var validator = new SettingsValidation.JwtSettings(Host("Production"), Options.Create(new OrganizationOptions { Servers = 2 }), new CurrentProcessRole(ProcessRole.All), new StartPurpose(IsCommand: true));

        Assert.True(validator.Validate(null, new JwtOptions()).Succeeded);
        Assert.False(validator.Validate(null, new JwtOptions { SigningKeyPath = broken }).Succeeded);
    }

    [Fact]
    public void A_web_process_has_the_public_half_of_the_key_and_never_the_private_one()
    {
        using var folder = new TemporaryFolder();
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publicHalf = Path.Combine(folder.Path, "jwt.pub.pem");
        var privateKey = Path.Combine(folder.Path, "jwt.pem");
        File.WriteAllText(publicHalf, key.ExportSubjectPublicKeyInfoPem());
        File.WriteAllText(privateKey, key.ExportPkcs8PrivateKeyPem());
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(publicHalf, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.SetUnixFileMode(privateKey, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        var validator = new SettingsValidation.JwtSettings(Host("Production"), Options.Create(new OrganizationOptions { AuthServers = 1, Processes = 3 }), new CurrentProcessRole(ProcessRole.Web));

        Assert.True(validator.Validate(null, new JwtOptions { VerificationKeyPaths = [publicHalf] }).Succeeded);
        Assert.Contains("SigningKeyPath", validator.Validate(null, new JwtOptions { SigningKeyPath = privateKey, VerificationKeyPaths = [publicHalf] }).FailureMessage, StringComparison.Ordinal);
        Assert.Contains("VerificationKeyPaths", validator.Validate(null, new JwtOptions { VerificationKeyPaths = [" "] }).FailureMessage, StringComparison.Ordinal);
        Assert.False(validator.Validate(null, new JwtOptions { VerificationKeyPaths = [privateKey] }).Succeeded);
        Assert.False(validator.Validate(null, new JwtOptions { VerificationKeyPaths = [Path.Combine(folder.Path, "missing.pem")] }).Succeeded);
    }

    [Fact]
    public void Organizations_without_roles_go_with_an_owner_that_has_no_password_to_derive_the_masters_role_from()
    {
        // Without a password in the owner's connection string the master has no application role: nothing to create.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = "Host=db;Database=odc;Username=odc",
        }).Build();

        Assert.True(new SettingsValidation.OrganizationSettings(configuration).Validate(null, new OrganizationOptions { SeparateRoles = false }).Succeeded);
    }

    [Fact]
    public void A_role_password_is_sent_as_its_scram_verifier()
    {
        var salt = Enumerable.Range(1, 16).Select(static b => (byte)b).ToArray();

        var verifier = ScramVerifier.Of("секретний пароль ролі", salt);

        var parts = verifier.Split('$');
        Assert.Equal("SCRAM-SHA-256", parts[0]);
        Assert.Equal($"{ScramVerifier.Iterations}:{Convert.ToBase64String(salt)}", parts[1]);
        var keys = parts[2].Split(':');
        var salted = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes("секретний пароль ролі"), salt, ScramVerifier.Iterations, HashAlgorithmName.SHA256, 32);
        Assert.Equal(Convert.ToBase64String(SHA256.HashData(HMACSHA256.HashData(salted, "Client Key"u8))), keys[0]);
        Assert.Equal(Convert.ToBase64String(HMACSHA256.HashData(salted, "Server Key"u8)), keys[1]);
        Assert.DoesNotContain("секретний", verifier, StringComparison.Ordinal);
        Assert.NotEqual(ScramVerifier.Of("секретний пароль ролі"), ScramVerifier.Of("секретний пароль ролі"));
    }

    /// <summary>
    /// The settings of the section of the rate limits: the host's and those of the modules, each in options of its own.
    /// </summary>
    /// <returns>The names.</returns>
    private static IEnumerable<string> RateLimitNames() => ServerAssemblies.Modules
        .Append(ServerAssemblies.Platform)
        .SelectMany(static a => a.GetTypes())
        .Where(static t => t.Name.EndsWith(nameof(RateLimitOptions), StringComparison.Ordinal))
        .SelectMany(static t => t.GetProperties())
        .Select(static p => p.Name);

    /// <summary>
    /// Asserts that options out of their ranges are refused.
    /// </summary>
    /// <typeparam name="TOptions">The options.</typeparam>
    /// <param name="provider">The services.</param>
    private static void AssertRefused<TOptions>(ServiceProvider provider)
        where TOptions : class
        => Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<TOptions>>().Value);

    /// <summary>
    /// The services of the checked settings in Production, bound from the given values.
    /// </summary>
    /// <param name="values">The configuration.</param>
    /// <returns>The services.</returns>
    private static ServiceProvider Validating(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return new ServiceCollection()
            .AddSingleton<IHostEnvironment>(Host("Production"))
            .AddSingleton<IConfiguration>(configuration)
            .Configure<OrganizationOptions>(configuration.GetSection(OrganizationOptions.SectionName))
            .Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName))
            .Configure<SeedOptions>(configuration.GetSection(SeedOptions.SectionName))
            .Configure<SessionLifetimeOptions>(configuration.GetSection(SessionLifetimeOptions.SectionName))
            .Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName))
            .Configure<HostFilteringOptions>(static options => options.AllowedHosts = ["odc.example.com"])
            .AddSettingsValidation()
            .BuildServiceProvider();
    }

    /// <summary>
    /// A host environment of a name.
    /// </summary>
    /// <param name="name">The environment name.</param>
    /// <returns>The environment.</returns>
    private static TestEnvironment Host(string name) => new() { EnvironmentName = name };

    /// <summary>
    /// A host environment of a name.
    /// </summary>
    private sealed class TestEnvironment : IHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Production";

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "ODC.Web";

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
