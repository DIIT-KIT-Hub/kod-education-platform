using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.UnitTests.Infrastructure.Identity;

/// <summary>
/// The JWT access and two-factor tokens: their form, their kinds, forged and expired ones, lifetimes on the service's own
/// clock (a <see cref="FakeTimeProvider"/>: nothing here depends on the machine's clock or on how long a test runs), and
/// the signing key.
/// </summary>
public sealed class JwtTokenTests : IDisposable
{
    /// <summary>
    /// The security stamp of the test user.
    /// </summary>
    private const string Stamp = "Z3XKQH7TL5WC2M4QJ6T5ECKBMFZ2TF7Q";

    /// <summary>
    /// The Data Protection provider shared by the keys of one test (a stand-in for the persisted key ring).
    /// </summary>
    private static readonly IDataProtectionProvider DataProtection = new EphemeralDataProtectionProvider();

    /// <summary>
    /// The content root that holds the generated signing key.
    /// </summary>
    private readonly string _root = Directory.CreateTempSubdirectory("odc-jwt-").FullName;

    /// <summary>
    /// The test user.
    /// </summary>
    private readonly Guid _userId = Guid.CreateVersion7();

    /// <summary>
    /// The clock of the token service.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The signing key.
    /// </summary>
    private readonly JwtSigningKey _key;

    /// <summary>
    /// The token service.
    /// </summary>
    private readonly JwtTokenService _tokens;

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtTokenTests"/> class.
    /// </summary>
    public JwtTokenTests()
    {
        _key = NewKey(_root);
        _tokens = NewService(_key, _clock);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _key.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Access_token_is_es256_typed_and_carries_the_user_and_sign_in_but_not_the_stamp()
    {
        var signIn = new SignInContext(Guid.CreateVersion7(), _clock.GetUtcNow().AddMinutes(-10), "mfa", IsPersistent: true);
        var issued = _tokens.IssueAccessToken(Claims(), signIn, _clock.GetUtcNow().AddHours(1), _clock.GetUtcNow());

        var token = new JsonWebToken(issued.Token);
        Assert.Equal("ES256", token.Alg);
        Assert.Equal(JwtDefaults.AccessTokenType, token.Typ);
        Assert.False(string.IsNullOrEmpty(token.Kid));
        Assert.Equal(_userId.ToString(), token.Subject);
        Assert.Equal(["chats.use", "documents.view"], token.Claims.Where(static c => c.Type == AppClaimTypes.Permission).Select(static c => c.Value).Order());
        Assert.DoesNotContain(Stamp, Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(issued.Token.Split('.')[1])), StringComparison.Ordinal);

        var result = await _tokens.ValidateAccessTokenAsync(issued.Token);
        Assert.True(result.IsValid, result.Exception?.Message);
        Assert.Equal(JwtDefaults.AuthenticationScheme, result.ClaimsIdentity.AuthenticationType);

        // The identity of the issuing request equals the validated one, including the claim issuer (antiforgery binds to it).
        Assert.Equal(result.ClaimsIdentity.FindFirst(AppClaimTypes.Subject)!.Issuer, issued.Identity.FindFirst(AppClaimTypes.Subject)!.Issuer);
        Assert.Equal(result.ClaimsIdentity.FindFirst(AppClaimTypes.Subject)!.Value, issued.Identity.FindFirst(AppClaimTypes.Subject)!.Value);

        var read = JwtTokenService.ReadSignIn(result.ClaimsIdentity);
        Assert.NotNull(read);
        Assert.Equal(signIn.Id, read.Id);
        Assert.Equal(signIn.AuthenticatedAt.ToUnixTimeSeconds(), read.AuthenticatedAt.ToUnixTimeSeconds());
        Assert.Equal("mfa", read.AuthenticationMethod);
        Assert.True(read.IsPersistent);
    }

    [Fact]
    public void Access_token_holds_only_the_listed_claims_and_nothing_that_names_the_person()
    {
        // JWT-09: anyone who reads the cookie (a copied profile of the browser, a log of a proxy) saw the name and the e-mail.
        // A claim added to the token on purpose is added here.
        var issued = _tokens.IssueAccessToken(
            [.. Claims(), new(AppClaimTypes.Email, "user@example.com"), new(AppClaimTypes.ShortName, "Шевченко Т. Г."), new(AppClaimTypes.Language, "uk"), new(AppClaimTypes.Photo, Guid.Empty.ToString()), new("odc:something-new", "value")],
            SignIn(_clock.GetUtcNow()) with { IsPersistent = true },
            _clock.GetUtcNow().AddHours(1),
            _clock.GetUtcNow());

        var token = new JsonWebToken(issued.Token);
        Assert.Equal(
            new[]
            {
                "aud", "client_id", "exp", "iat", "iss", "jti", "nbf",
                AppClaimTypes.Subject, AppClaimTypes.Language, AppClaimTypes.Photo, AppClaimTypes.Permission,
                AppClaimTypes.SessionId, AppClaimTypes.AuthenticationTime, AppClaimTypes.AuthenticationMethod, AppClaimTypes.Persistent,
            }.Order(StringComparer.Ordinal),
            token.Claims.Select(static c => c.Type).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal("odc-web", token.GetClaim("client_id").Value);
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(issued.Token.Split('.')[1]));
        Assert.DoesNotContain("user@example.com", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_is_replaced_without_refusing_the_tokens_of_the_other_one()
    {
        // JWT-07: the servers get the new key one after another; whichever signed, the others accept it by its kid.
        using var former = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var next = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var (formerKey, formerPublic) = Write("former", former);
        var (nextKey, nextPublic) = Write("next", next);

        using var before = NewKey(_root, formerKey, verificationPaths: [nextPublic]);
        using var after = NewKey(_root, nextKey, verificationPaths: [" ", formerPublic]);
        using var done = NewKey(_root, nextKey);
        var (old, current, last) = (NewService(before, _clock), NewService(after, _clock), NewService(done, _clock));
        var ofFormer = old.IssueAccessToken(Claims(), SignIn(_clock.GetUtcNow()), _clock.GetUtcNow().AddHours(1), _clock.GetUtcNow()).Token;
        var ofNext = current.IssueAccessToken(Claims(), SignIn(_clock.GetUtcNow()), _clock.GetUtcNow().AddHours(1), _clock.GetUtcNow()).Token;

        Assert.Equal([after.SecurityKey.KeyId, before.SecurityKey.KeyId], after.VerificationKeys.Select(static k => k.KeyId));
        foreach (var service in new[] { old, current })
        {
            Assert.True((await service.ValidateAccessTokenAsync(ofFormer)).IsValid);
            Assert.True((await service.ValidateAccessTokenAsync(ofNext)).IsValid);
        }

        Assert.False((await last.ValidateAccessTokenAsync(ofFormer)).IsValid);
        Assert.False((await _tokens.ValidateAccessTokenAsync(ofFormer)).IsValid);

        (string Private, string Public) Write(string name, ECDsa key)
        {
            var paths = (Path.Combine(_root, name + ".pem"), Path.Combine(_root, name + ".pub.pem"));
            File.WriteAllText(paths.Item1, key.ExportPkcs8PrivateKeyPem());
            File.WriteAllText(paths.Item2, key.ExportSubjectPublicKeyInfoPem());
            return paths;
        }
    }

    [Fact]
    public void A_verification_key_must_be_p256_too()
    {
        var path = Path.Combine(_root, "p384.pub.pem");
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        File.WriteAllText(path, p384.ExportSubjectPublicKeyInfoPem());

        Assert.Throws<InvalidOperationException>(() => NewKey(_root, verificationPaths: [path]).Dispose());
    }

    [Fact]
    public async Task Token_kinds_cannot_stand_in_for_each_other()
    {
        var access = Issue(_clock.GetUtcNow()).Token;
        var (twoFactor, _) = _tokens.IssueTwoFactor([new Claim(ClaimTypes.Name, _userId.ToString())], _clock.GetUtcNow());

        Assert.True((await _tokens.ValidateAccessTokenAsync(access)).IsValid);
        Assert.True((await _tokens.ValidateTwoFactorTokenAsync(twoFactor)).IsValid);
        Assert.False((await _tokens.ValidateAccessTokenAsync(twoFactor)).IsValid);
        Assert.False((await _tokens.ValidateTwoFactorTokenAsync(access)).IsValid);
    }

    [Fact]
    public async Task Tampered_unsigned_and_foreign_tokens_are_rejected()
    {
        var parts = Issue(_clock.GetUtcNow()).Token.Split('.');

        // A payload with an extra permission keeps the old signature.
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1])).Replace("chats.use", "roles.manage", StringComparison.Ordinal);
        Assert.False((await _tokens.ValidateAccessTokenAsync($"{parts[0]}.{Base64UrlEncoder.Encode(payload)}.{parts[2]}")).IsValid);

        // "alg": "none" (RFC 8725 §2.1).
        var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"at+jwt"}""");
        Assert.False((await _tokens.ValidateAccessTokenAsync($"{header}.{parts[1]}.")).IsValid);

        // Signed by another key.
        var otherRoot = Directory.CreateTempSubdirectory("odc-jwt-").FullName;
        try
        {
            using var otherKey = NewKey(otherRoot);
            var foreign = NewService(otherKey, _clock).IssueAccessToken(Claims(), SignIn(_clock.GetUtcNow()), _clock.GetUtcNow().AddHours(1), _clock.GetUtcNow());
            Assert.False((await _tokens.ValidateAccessTokenAsync(foreign.Token)).IsValid);
        }
        finally
        {
            Directory.Delete(otherRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Expired_tokens_are_rejected_and_never_outlive_the_sign_in()
    {
        // Five minutes of lifetime, then the clock moves on.
        var token = Issue(_clock.GetUtcNow()).Token;
        _clock.Advance(TimeSpan.FromMinutes(6));
        var result = await _tokens.ValidateAccessTokenAsync(token);
        Assert.False(result.IsValid);
        Assert.IsType<SecurityTokenExpiredException>(result.Exception, exactMatch: false);

        // An access token ends with its sign-in, even when that is sooner than its own lifetime (5 minutes).
        var now = _clock.GetUtcNow();
        var late = _tokens.IssueAccessToken(Claims(), SignIn(now), now.AddMinutes(2), now);
        Assert.True(late.ExpiresAt <= now.AddMinutes(2));
        Assert.Throws<SignInEndedException>(() => _tokens.IssueAccessToken(Claims(), SignIn(now), now.AddSeconds(-1), now));

        // The times of a token are whole seconds: a sign-in that ends within this one gets none (review R1-C03).
        Assert.Throws<SignInEndedException>(() => _tokens.IssueAccessToken(Claims(), SignIn(now), now.AddMilliseconds(500), now));
    }

    [Fact]
    public async Task Lifetimes_are_checked_on_the_clock_the_tokens_are_issued_with()
    {
        var clock = new FakeTimeProvider(_clock.GetUtcNow().AddHours(2));
        var tokens = NewService(_key, clock);
        var now = clock.GetUtcNow();

        // Issued two hours "ahead" of the other service's clock: valid on its own clock, not yet valid on the other one.
        var issued = tokens.IssueAccessToken(Claims(), SignIn(now), now.AddHours(1), now);
        Assert.True((await tokens.ValidateAccessTokenAsync(issued.Token)).IsValid);
        var early = await _tokens.ValidateAccessTokenAsync(issued.Token);
        Assert.IsType<SecurityTokenNotYetValidException>(early.Exception, exactMatch: false);

        // A token of the earlier clock has expired by the later one, and says so (not a forgery).
        var expired = await tokens.ValidateAccessTokenAsync(Issue(_clock.GetUtcNow()).Token);
        Assert.IsType<SecurityTokenExpiredException>(expired.Exception, exactMatch: false);
    }

    [Fact]
    public void The_generated_key_is_kept_encrypted_and_reused()
    {
        var file = Path.Combine(_root, "App_Data", "keys", "jwt-signing-key.bin");
        Assert.True(File.Exists(file));
        Assert.DoesNotContain("PRIVATE KEY", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Equal([file], Directory.GetFiles(Path.GetDirectoryName(file)!));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }

        // The same Data Protection keys read the same signing key: tokens survive a restart.
        using var again = NewKey(_root);
        Assert.Equal(_key.SecurityKey.KeyId, again.SecurityKey.KeyId);
    }

    [Fact]
    public void A_pem_key_must_be_p256_or_rsa_of_2048_bits()
    {
        var path = Path.Combine(_root, "key.pem");
#pragma warning disable CA5385, S4426 // A weak key on purpose: it must be refused.
        using (var weak = RSA.Create(1024))
#pragma warning restore CA5385, S4426
        {
            File.WriteAllText(path, weak.ExportPkcs8PrivateKeyPem());
        }

        Assert.Throws<InvalidOperationException>(() => NewKey(_root, path).Dispose());

        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        File.WriteAllText(path, p384.ExportPkcs8PrivateKeyPem());
        Assert.Throws<InvalidOperationException>(() => NewKey(_root, path).Dispose());

        using var p256 = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        File.WriteAllText(path, p256.ExportSubjectPublicKeyInfoPem());
        Assert.ThrowsAny<Exception>(() => NewKey(_root, path).Dispose());

        File.WriteAllText(path, p256.ExportEncryptedPkcs8PrivateKeyPem("secret", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 100_000)));
        using var loaded = NewKey(_root, path, "secret");
        Assert.Equal(SecurityAlgorithms.EcdsaSha256, loaded.SigningCredentials.Algorithm);

        using var rsa = RSA.Create(2048);
        foreach (var pem in new[] { rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportRSAPrivateKeyPem() })
        {
            File.WriteAllText(path, pem);
            using var strong = NewKey(_root, path);
            Assert.Equal(SecurityAlgorithms.RsaSha256, strong.SigningCredentials.Algorithm);
        }
    }

    /// <summary>
    /// Creates a signing key.
    /// </summary>
    /// <param name="root">The content root.</param>
    /// <param name="pemPath">A PEM file, or <see langword="null"/> to generate a key.</param>
    /// <param name="password">The password of an encrypted PEM file.</param>
    /// <param name="verificationPaths">The PEM files of further keys whose tokens are accepted.</param>
    /// <returns>The key.</returns>
    private static JwtSigningKey NewKey(string root, string? pemPath = null, string? password = null, params string[] verificationPaths)
        => new(
            Options.Create(new JwtOptions { SigningKeyPath = pemPath, SigningKeyPassword = password, VerificationKeyPaths = [.. verificationPaths] }),
            new TestEnvironment(root),
            DataProtection,
            NullLogger<JwtSigningKey>.Instance);

    /// <summary>
    /// Creates a token service.
    /// </summary>
    /// <param name="key">The signing key.</param>
    /// <param name="clock">The clock lifetimes are checked against.</param>
    /// <returns>The service.</returns>
    private static JwtTokenService NewService(JwtSigningKey key, TimeProvider clock)
        => new(
            new JwtVerificationKeys(key),
            Options.Create(new JwtOptions()),
            Options.Create(new IdentityOptions { ClaimsIdentity = { UserIdClaimType = AppClaimTypes.Subject, UserNameClaimType = AppClaimTypes.Name } }),
            clock,
            key);

    /// <summary>
    /// Creates a sign-in that happened at a moment.
    /// </summary>
    /// <param name="at">The moment.</param>
    /// <returns>The sign-in.</returns>
    private static SignInContext SignIn(DateTimeOffset at) => new(Guid.CreateVersion7(), at, "mfa", IsPersistent: false);

    /// <summary>
    /// Builds the claims the Identity claims factory produces for the test user.
    /// </summary>
    /// <returns>The claims.</returns>
    private List<Claim> Claims() =>
    [
        new(AppClaimTypes.Subject, _userId.ToString()),
        new(AppClaimTypes.Name, "user@example.com"),
        new(new IdentityOptions().ClaimsIdentity.SecurityStampClaimType, Stamp),
        new(AppClaimTypes.FullName, "Шевченко Тарас Григорович"),
        new(AppClaimTypes.Permission, "documents.view"),
        new(AppClaimTypes.Permission, "chats.use"),
    ];

    /// <summary>
    /// Issues an access token for a sign-in that happened at <paramref name="now"/>.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns>The token.</returns>
    private IssuedAccessToken Issue(DateTimeOffset now) => _tokens.IssueAccessToken(Claims(), SignIn(now), now.AddHours(8), now);

    /// <summary>
    /// A host environment with a content root.
    /// </summary>
    /// <param name="root">The content root.</param>
    private sealed class TestEnvironment(string root) : IHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = Environments.Development;

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "ODC.Tests";

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = root;

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
