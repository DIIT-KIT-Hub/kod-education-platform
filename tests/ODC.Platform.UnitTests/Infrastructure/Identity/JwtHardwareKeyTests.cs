using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Shared.Auditing;

namespace ODC.Platform.UnitTests.Infrastructure.Identity;

/// <summary>
/// The signing key in hardware, opened by the code of the real one from the system's software store
/// (<see cref="SoftwareKeyStore"/>): the tokens, the <c>kid</c>, the replacement of a key, many signatures at once and what
/// is refused. No test here has seen an HSM or a TPM.
/// </summary>
public sealed class JwtHardwareKeyTests : IDisposable
{
    /// <summary>
    /// The content root.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The keys.
    /// </summary>
    private readonly SoftwareKeyStore _store = new();

    /// <summary>
    /// The clock of the token service.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero));

    /// <inheritdoc />
    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    [Theory]
    [InlineData("P-256", SecurityAlgorithms.EcdsaSha256)]
    [InlineData("2048", SecurityAlgorithms.RsaSha256)]
    public async Task A_key_in_hardware_signs_the_tokens_under_the_kid_of_the_same_key_in_a_file(string kind, string algorithm)
    {
        SoftwareKeyStore.SkipWithoutSupport();
        var hardware = _store.Create(kind);
        using var key = NewKey(new JwtOptions { HardwareKey = hardware });
        using var other = NewKey(new JwtOptions { VerificationKeyPaths = [_store.WritePublicHalf(hardware)] });
        var token = Issue(key);

        Assert.Equal(algorithm, key.SigningCredentials.Algorithm);
        Assert.Equal(other.VerificationKeys[1].KeyId, key.SecurityKey.KeyId);
        Assert.Equal(key.SecurityKey.KeyId, key.VerificationKeys[0].KeyId);
        Assert.True(await AcceptsAsync(key, token));
        Assert.True(await AcceptsAsync(other, token));
        Assert.True(key.IsConfigured);
        Assert.Null(key.FilePath);
        Assert.True(key.CanSign());
    }

    [Fact]
    public async Task A_file_and_hardware_replace_each_other_without_refusing_a_token()
    {
        SoftwareKeyStore.SkipWithoutSupport();
        var hardware = _store.Create("P-256");
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var privateFile = Path.Combine(_folder.Path, "jwt.pem");
        var publicFile = Path.Combine(_folder.Path, "jwt.pub.pem");
        await File.WriteAllTextAsync(privateFile, ecdsa.ExportPkcs8PrivateKeyPem(), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(publicFile, ecdsa.ExportSubjectPublicKeyInfoPem(), TestContext.Current.CancellationToken);

        using var inFile = NewKey(new JwtOptions { SigningKeyPath = privateFile, VerificationKeyPaths = [_store.WritePublicHalf(hardware)] });
        using var inHardware = NewKey(new JwtOptions { HardwareKey = hardware, VerificationKeyPaths = [publicFile] });

        foreach (var token in new[] { Issue(inFile), Issue(inHardware) })
        {
            Assert.True(await AcceptsAsync(inFile, token));
            Assert.True(await AcceptsAsync(inHardware, token));
        }
    }

    [Fact]
    public async Task Hardware_that_does_not_answer_is_a_key_that_is_unavailable()
    {
        SoftwareKeyStore.SkipWithoutSupport();
        using var key = NewKey(new JwtOptions { HardwareKey = _store.Create("P-256") });
        var service = NewService(key);
        using var taken = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        // Another signature holds the device and never comes back within the wait of the next one.
        var held = Task.Run(
            () => JwtHardwareLane.Run(() =>
            {
                taken.Set();
                release.Wait(TestContext.Current.CancellationToken);
                return 0;
            }),
            TestContext.Current.CancellationToken);
        taken.Wait(TestContext.Current.CancellationToken);
        try
        {
            Assert.Throws<SigningKeyUnavailableException>(() => Issue(service));
        }
        finally
        {
            release.Set();
            await held;
        }

        Assert.NotEmpty(Issue(service));
    }

    [Fact]
    public async Task Review13_R1_hardware_that_stalled_is_asked_by_one_request_at_a_time()
    {
        SoftwareKeyStore.SkipWithoutSupport();
        using var key = NewKey(new JwtOptions { HardwareKey = _store.Create("P-256") });
        var service = NewService(key);
        using var taken = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var refused = 0;
        Task<string?>[] attempts = [];

        var held = Task.Run(
            () => JwtHardwareLane.Run(() =>
            {
                taken.Set();
                release.Wait(TestContext.Current.CancellationToken);
                return 0;
            }),
            TestContext.Current.CancellationToken);
        taken.Wait(TestContext.Current.CancellationToken);
        try
        {
            // The first request waits its whole turn and finds the device silent.
            Assert.Throws<SigningKeyUnavailableException>(() => Issue(service));
            Assert.True(JwtHardwareLane.IsStalled);

            // From then on one request waits to find out whether the device answers again; the others are refused at
            // once and hold no thread of the server for the whole wait (review R1-D07).
            attempts = [.. Enumerable.Range(0, 4).Select(_ => Task.Run(Try, TestContext.Current.CancellationToken))];
            await Eventually.UntilAsync(() => Volatile.Read(ref refused) == 3, TimeSpan.FromSeconds(5), "three of four requests refused without the wait");
            _ = Assert.Single(attempts, static attempt => !attempt.IsCompleted);
        }
        finally
        {
            release.Set();
            await held;
        }

        // The device answered: the request that waited is served, and everybody after it.
        var tokens = await Task.WhenAll(attempts);
        Assert.Single(tokens, static token => token is not null);
        Assert.False(JwtHardwareLane.IsStalled);
        Assert.NotEmpty(Issue(service));

        string? Try()
        {
            try
            {
                return Issue(service);
            }
            catch (SigningKeyUnavailableException)
            {
                Interlocked.Increment(ref refused);
                return null;
            }
        }
    }

    [Theory]
    [InlineData("P-256")]
    [InlineData("2048")]
    public async Task Many_requests_sign_at_once(string kind)
    {
        SoftwareKeyStore.SkipWithoutSupport();
        using var key = NewKey(new JwtOptions { HardwareKey = _store.Create(kind) });
        var service = NewService(key);
        var tokens = new ConcurrentBag<string>();

        Parallel.For(
            0,
            300,
            new ParallelOptions { MaxDegreeOfParallelism = 32, CancellationToken = TestContext.Current.CancellationToken },
            _ => tokens.Add(Issue(service)));

        Assert.Equal(300, tokens.Distinct(StringComparer.Ordinal).Count());
        foreach (var token in tokens)
        {
            Assert.True((await service.ValidateAccessTokenAsync(token)).IsValid);
        }
    }

    [Theory]
    [InlineData("P-384")]
    [InlineData("1024")]
    public void A_key_of_another_kind_is_refused(string kind)
    {
        SoftwareKeyStore.SkipWithoutSupport();
        var options = new JwtOptions { HardwareKey = _store.Create(kind) };

        var problem = JwtHardwareKey.FindProblem(options);

        Assert.Contains("must be an ECDSA P-256 key", problem, StringComparison.Ordinal);
        Assert.Contains(SoftwareKeyStore.Provider, problem, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => NewKey(options).Dispose());
    }

    [Fact]
    public void A_missing_key_and_an_unknown_provider_are_refused_without_naming_the_key()
    {
        SoftwareKeyStore.SkipWithoutSupport();
        var missing = _store.Missing();
        var unknown = new JwtHardwareKeyOptions { Provider = "odc-no-such-provider", Key = missing.Key };

        foreach (var hardware in new[] { missing, unknown })
        {
            var problem = JwtHardwareKey.FindProblem(new JwtOptions { HardwareKey = hardware });

            Assert.Contains($"the provider '{hardware.Provider}' gives no key that signs", problem, StringComparison.Ordinal);
            Assert.DoesNotContain(hardware.Key!, problem, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_settings_name_one_whole_key_and_no_pin()
    {
        var whole = new JwtHardwareKeyOptions { Provider = "pkcs11", Key = "pkcs11:object=jwt?pin-source=file:/run/secrets/pin" };

        Assert.False(JwtHardwareKey.IsConfigured(new JwtOptions()));
        Assert.Null(JwtHardwareKey.FindProblem(new JwtOptions()));
        Assert.Null(JwtHardwareKey.FindSettingsProblem(new JwtOptions { HardwareKey = whole }, isSupported: true));
        Refuses(new JwtOptions { HardwareKey = whole }, "only on Linux and Windows", isSupported: false);
        Refuses(new JwtOptions { HardwareKey = whole, SigningKeyPath = "jwt.pem" }, "both set");
        Refuses(new JwtOptions { HardwareKey = new() { Provider = "pkcs11", Key = " " } }, "both Provider and Key");
        Refuses(new JwtOptions { HardwareKey = new() { Key = "handle:0x81000001" } }, "both Provider and Key");
        Refuses(new JwtOptions { HardwareKey = new() { MachineKey = true } }, "both Provider and Key");

        var pin = new JwtOptions { HardwareKey = new() { Provider = "pkcs11", Key = "pkcs11:object=jwt?PIN-value=246813" } };
        Refuses(pin, "pin-source");
        Assert.DoesNotContain("246813", JwtHardwareKey.FindProblem(pin), StringComparison.Ordinal);

        static void Refuses(JwtOptions options, string reason, bool isSupported = true)
        {
            Assert.True(JwtHardwareKey.IsConfigured(options));
            Assert.Contains(reason, JwtHardwareKey.FindSettingsProblem(options, isSupported), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_private_key_is_not_given_out()
    {
        SoftwareKeyStore.SkipWithoutSupport();
        foreach (var kind in new[] { "P-256", "2048" })
        {
            var (signing, publicHalf) = JwtHardwareKey.Open(new JwtOptions { HardwareKey = _store.Create(kind) });
            using (signing)
            using (publicHalf)
            {
                Assert.Throws<CryptographicException>(() => signing is RSA rsa ? rsa.ExportParameters(true).D : ((ECDsa)signing).ExportParameters(true).D);
                Assert.Equal(publicHalf.ExportSubjectPublicKeyInfo(), signing.ExportSubjectPublicKeyInfo());
            }
        }
    }

    [Fact]
    public async Task A_start_tells_nothing_of_a_key_in_hardware()
    {
        SoftwareKeyStore.SkipWithoutSupport();
        var options = Options.Create(new JwtOptions { HardwareKey = _store.Create("P-256") });
        var audit = new RecordingAudit();
        var logger = new RecordingLogger<JwtKeyMonitor>();
        using var key = NewKey(options.Value);
        await using var services = new ServiceCollection().AddSingleton(key).AddSingleton<IAuditLogger>(audit).BuildServiceProvider();
        using var monitor = new JwtKeyMonitor(
            services.GetRequiredService<IServiceScopeFactory>(),
            options,
            _folder.Environment,
            new FakeTimeProvider(DateTimeOffset.UtcNow.AddYears(5)),
            logger);

        await monitor.StartAsync(TestContext.Current.CancellationToken);
        await monitor.ExecuteTask!;

        Assert.Empty(logger.Messages);
        Assert.Empty(audit.Actions());
        Assert.Empty(_folder.Files());
    }

    /// <summary>
    /// Issues an access token.
    /// </summary>
    /// <param name="service">The token service.</param>
    /// <returns>The token.</returns>
    private string Issue(JwtTokenService service)
    {
        var now = _clock.GetUtcNow();
        return service.IssueAccessToken(
            [new Claim(AppClaimTypes.Subject, Guid.CreateVersion7().ToString())],
            new SignInContext(Guid.CreateVersion7(), now, "mfa", IsPersistent: false),
            now.AddHours(1),
            now).Token;
    }

    /// <summary>
    /// Issues an access token with a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The token.</returns>
    private string Issue(JwtSigningKey key) => Issue(NewService(key));

    /// <summary>
    /// Tells whether a server with a key accepts a token.
    /// </summary>
    /// <param name="key">The server's key.</param>
    /// <param name="token">The token.</param>
    /// <returns>The result.</returns>
    private async Task<bool> AcceptsAsync(JwtSigningKey key, string token) => (await NewService(key).ValidateAccessTokenAsync(token)).IsValid;

    /// <summary>
    /// Creates a token service.
    /// </summary>
    /// <param name="key">The signing key.</param>
    /// <returns>The service.</returns>
    private JwtTokenService NewService(JwtSigningKey key) => new(new JwtVerificationKeys(key), Options.Create(new JwtOptions()), Options.Create(new IdentityOptions()), _clock, key);

    /// <summary>
    /// Creates the key of a server.
    /// </summary>
    /// <param name="options">The token options.</param>
    /// <returns>The key.</returns>
    private JwtSigningKey NewKey(JwtOptions options)
        => new(Options.Create(options), _folder.Environment, new EphemeralDataProtectionProvider(), NullLogger<JwtSigningKey>.Instance);
}
