using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
/// Tokens the cabinet must refuse (JWT-N4; RFC 7515, 7519, 8725 and 9068): each is written by hand, since a library would
/// not make most of them, and signed with the server's own key wherever the signature is not what is wrong — so only the
/// rule under test can refuse it. The untouched token of the same helper is accepted.
/// </summary>
public sealed class JwtForgeryTests : IDisposable
{
    /// <summary>
    /// The Data Protection keys every server of these tests shares.
    /// </summary>
    private static readonly IDataProtectionProvider Shared = new EphemeralDataProtectionProvider();

    /// <summary>
    /// The content root with the key files.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The clock of the token service.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The server's P-256 key.
    /// </summary>
    private readonly ECDsa _ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>
    /// An RSA key: the server's in the tests of RS256.
    /// </summary>
    private readonly RSA _rsa = RSA.Create(2048);

    /// <summary>
    /// The signing key of a server with the P-256 key.
    /// </summary>
    private readonly JwtSigningKey _key;

    /// <summary>
    /// The token service of that server.
    /// </summary>
    private readonly JwtTokenService _tokens;

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtForgeryTests"/> class.
    /// </summary>
    public JwtForgeryTests()
    {
        _key = NewKey("ec.pem", _ecdsa.ExportPkcs8PrivateKeyPem());
        _tokens = NewService(_key);
    }

    /// <summary>
    /// Gets the current moment in seconds.
    /// </summary>
    private long Now => _clock.GetUtcNow().ToUnixTimeSeconds();

    /// <inheritdoc />
    public void Dispose()
    {
        _key.Dispose();
        _ecdsa.Dispose();
        _rsa.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task A_token_written_by_hand_as_the_cabinet_writes_it_is_accepted()
    {
        var result = await _tokens.ValidateAccessTokenAsync(Sign(Header(), Payload()));

        Assert.True(result.IsValid, result.Exception?.Message);
        Assert.Equal("mfa", JwtTokenService.ReadSignIn(result.ClaimsIdentity)?.AuthenticationMethod);
    }

    [Fact]
    public void The_cabinet_writes_the_methods_as_an_array_and_the_short_type()
    {
        var now = _clock.GetUtcNow();
        var parts = _tokens.IssueAccessToken([new Claim(AppClaimTypes.Subject, Guid.CreateVersion7().ToString())], new SignInContext(Guid.CreateVersion7(), now, "mfa", IsPersistent: false), now.AddHours(1), now).Token.Split('.');

        using var header = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[0]));
        using var payload = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1]));
        Assert.Equal("at+jwt", header.RootElement.GetProperty("typ").GetString());
        Assert.Equal("""["mfa"]""", payload.RootElement.GetProperty("amr").GetRawText());
        Assert.Equal(JsonValueKind.Number, payload.RootElement.GetProperty("auth_time").ValueKind);
        Assert.Equal(JsonValueKind.String, payload.RootElement.GetProperty("aud").ValueKind);
    }

    [Fact]
    public async Task The_public_key_is_no_shared_secret()
    {
        // RFC 8725 §2.1: HS256 with the bytes of the public key, which nobody hides, as the secret.
        var header = Header();
        header["alg"] = "HS256";
        var input = Input(header.ToJsonString(), Payload().ToJsonString());
        foreach (var secret in new[] { Encoding.ASCII.GetBytes(_ecdsa.ExportSubjectPublicKeyInfoPem()), _ecdsa.ExportSubjectPublicKeyInfo() })
        {
            await RefusedAsync($"{input}.{Base64Url.EncodeToString(HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes(input)))}");
        }
    }

    [Theory]
    [InlineData("es256")]
    [InlineData("none")]
    [InlineData("None")]
    [InlineData("NONE")]
    [InlineData("ES384")]
    [InlineData("RS256")]
    [InlineData("PS256")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Another_algorithm_is_refused_with_and_without_a_signature(string? algorithm)
    {
        var header = Header();
        header.Remove("alg");
        if (algorithm is not null)
        {
            header["alg"] = algorithm;
        }

        await RefusedAsync(Sign(header, Payload()));
        await RefusedAsync(Input(header.ToJsonString(), Payload().ToJsonString()) + ".");
        await RefusedAsync(Input(header.ToJsonString(), Payload().ToJsonString()));
    }

    [Fact]
    public async Task A_key_is_found_only_by_its_kid()
    {
        var header = Header();
        header.Remove("kid");
        await RefusedAsync(Sign(header, Payload()));

        // The thumbprint of a certificate names no key either.
        header["x5t"] = _key.SecurityKey.KeyId;
        await RefusedAsync(Sign(header, Payload()));

        foreach (var kid in new[] { string.Empty, "unknown", _key.SecurityKey.KeyId.ToUpperInvariant() })
        {
            header["kid"] = kid;
            await RefusedAsync(Sign(header, Payload()));
        }
    }

    [Fact]
    public async Task A_key_the_token_brings_is_never_used()
    {
        using var attacker = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var point = attacker.ExportParameters(includePrivateParameters: false).Q;
        var brought = new Dictionary<string, Func<JsonNode>>(StringComparer.Ordinal)
        {
            ["jwk"] = () => new JsonObject { ["kty"] = "EC", ["crv"] = "P-256", ["x"] = Base64Url.EncodeToString(point.X), ["y"] = Base64Url.EncodeToString(point.Y) },
            ["jku"] = static () => JsonValue.Create("https://attacker.example/keys.json"),
            ["x5u"] = static () => JsonValue.Create("https://attacker.example/key.pem"),
        };
        foreach (var (name, value) in brought)
        {
            foreach (var kid in new[] { _key.SecurityKey.KeyId, "attacker" })
            {
                var header = Header();
                header["kid"] = kid;
                header[name] = value();
                await RefusedAsync(Sign(header, Payload(), attacker));
            }
        }
    }

    [Theory]
    [InlineData("iss", "urn:attacker")]
    [InlineData("iss", "URN:ODC")]
    [InlineData("iss", "urn:odc/")]
    [InlineData("iss", null)]
    [InlineData("aud", "urn:other")]
    [InlineData("aud", "urn:odc:web/")]
    [InlineData("aud", "urn:odc:web:2fa")]
    [InlineData("aud", null)]
    [InlineData("sub", "")]
    [InlineData("sub", null)]
    [InlineData("client_id", "another")]
    [InlineData("client_id", null)]
    [InlineData("jti", null)]
    [InlineData("iat", null)]
    [InlineData("exp", null)]
    [InlineData("auth_time", null)]
    [InlineData("auth_time", "1793610000")]
    [InlineData("sid", null)]
    [InlineData("amr", "mfa")]
    public async Task A_missing_or_foreign_claim_is_refused(string claim, string? value)
    {
        var payload = Payload();
        payload.Remove(claim);
        if (value is not null)
        {
            payload[claim] = value;
        }

        await RefusedAsync(Sign(Header(), payload));
    }

    [Theory]
    [InlineData("at+jwt", true)]
    [InlineData("AT+JWT", true)]
    [InlineData("application/at+jwt", true)]
    [InlineData("Application/AT+jwt", true)]
    [InlineData("JWT", false)]
    [InlineData("2fa+jwt", false)]
    [InlineData("application/2fa+jwt", false)]
    [InlineData("application/application/at+jwt", false)]
    [InlineData("text/at+jwt", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public async Task The_type_is_required_in_either_of_its_forms(string? type, bool accepted)
    {
        var header = Header();
        header.Remove("typ");
        if (type is not null)
        {
            header["typ"] = type;
        }

        Assert.Equal(accepted, (await _tokens.ValidateAccessTokenAsync(Sign(header, Payload()))).IsValid);
    }

    [Fact]
    public async Task The_pending_sign_in_has_the_same_two_forms_of_its_type()
    {
        var payload = Payload();
        payload["aud"] = "urn:odc:web:2fa";
        foreach (var (type, accepted) in new[] { ("2fa+jwt", true), ("application/2fa+jwt", true), ("at+jwt", false) })
        {
            var header = Header();
            header["typ"] = type;
            Assert.Equal(accepted, (await _tokens.ValidateTwoFactorTokenAsync(Sign(header, payload))).IsValid);
        }

        payload.Remove("jti");
        var pending = Header();
        pending["typ"] = "2fa+jwt";
        Assert.False((await _tokens.ValidateTwoFactorTokenAsync(Sign(pending, payload))).IsValid);
    }

    [Fact]
    public async Task A_signature_of_zeros_is_refused()
    {
        // RFC 8725bis: r = s = 0 passed for any message where the range of both was not checked.
        var input = Input(Header().ToJsonString(), Payload().ToJsonString());
        foreach (var length in new[] { 0, 1, 63, 64, 65 })
        {
            await RefusedAsync($"{input}.{Base64Url.EncodeToString(new byte[length])}");
        }
    }

    [Fact]
    public async Task An_rsa_key_takes_rs256_and_an_ec_key_es256_only()
    {
        using var key = NewKey("rsa.pem", _rsa.ExportPkcs8PrivateKeyPem());
        var service = NewService(key);
        var now = _clock.GetUtcNow();
        var issued = service.IssueAccessToken([new Claim(AppClaimTypes.Subject, Guid.CreateVersion7().ToString())], new SignInContext(Guid.CreateVersion7(), now, "mfa", IsPersistent: false), now.AddHours(1), now).Token;
        Assert.True((await service.ValidateAccessTokenAsync(issued)).IsValid);
        await RefusedAsync(issued);

        var header = Header();
        header["alg"] = "RS256";
        header["kid"] = key.SecurityKey.KeyId;
        Assert.True((await service.ValidateAccessTokenAsync(SignRsa(header))).IsValid);

        // The RSA signature under the EC key's name, and each header under the other kind of key.
        header["kid"] = _key.SecurityKey.KeyId;
        await RefusedAsync(SignRsa(header));
        header["kid"] = key.SecurityKey.KeyId;
        header["alg"] = "ES256";
        Assert.False((await service.ValidateAccessTokenAsync(Sign(header, Payload()))).IsValid);
        Assert.False((await service.ValidateAccessTokenAsync(SignRsa(header))).IsValid);

        // Another algorithm of the very same RSA key.
        header["alg"] = "RS512";
        var input = Input(header.ToJsonString(), Payload().ToJsonString());
        Assert.False((await service.ValidateAccessTokenAsync($"{input}.{Base64Url.EncodeToString(_rsa.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1))}")).IsValid);

        string SignRsa(JsonObject signedHeader)
        {
            var text = Input(signedHeader.ToJsonString(), Payload().ToJsonString());
            return $"{text}.{Base64Url.EncodeToString(_rsa.SignData(Encoding.ASCII.GetBytes(text), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))}";
        }
    }

    [Fact]
    public async Task Keys_of_both_kinds_are_accepted_while_one_replaces_the_other()
    {
        var publicKey = Path.Combine(_folder.Path, "ec.pub.pem");
        await File.WriteAllTextAsync(publicKey, _ecdsa.ExportSubjectPublicKeyInfoPem(), TestContext.Current.CancellationToken);
        using var key = NewKey("rsa.pem", _rsa.ExportPkcs8PrivateKeyPem(), publicKey);

        Assert.True((await NewService(key).ValidateAccessTokenAsync(Sign(Header(), Payload()))).IsValid);
    }

    [Fact]
    public async Task Times_are_checked_on_the_injected_clock_to_the_second()
    {
        // The clocks may differ by 30 s (JwtOptions.ClockSkew); "on or after" the end is over (RFC 7519 §4.1.4).
        Assert.True((await WithAsync("exp", Now - 29)).IsValid);
        Assert.IsType<SecurityTokenExpiredException>((await WithAsync("exp", Now - 30)).Exception, exactMatch: false);
        Assert.True((await WithAsync("nbf", Now + 30)).IsValid);
        Assert.IsType<SecurityTokenNotYetValidException>((await WithAsync("nbf", Now + 31)).Exception, exactMatch: false);

        Task<TokenValidationResult> WithAsync(string claim, long moment)
        {
            var payload = Payload();
            payload[claim] = moment;
            return _tokens.ValidateAccessTokenAsync(Sign(Header(), payload));
        }
    }

    [Fact]
    public async Task A_critical_extension_is_refused()
    {
        foreach (var names in new[] { new JsonArray("urn:unknown"), new JsonArray("exp"), new JsonArray() })
        {
            var header = Header();
            header["crit"] = names;
            header["urn:unknown"] = true;
            await RefusedAsync(Sign(header, Payload()));
        }
    }

    [Fact]
    public async Task Only_a_strict_compact_jws_is_read()
    {
        var header = Header().ToJsonString();
        var payload = Payload().ToJsonString();
        var token = SignText(header, payload);
        foreach (var other in new[]
        {
            string.Empty,
            "token",
            "..",
            token + ".",
            token + ".a.b",
            "." + token,
            token + "=",
            token + " ",
            token + "\n",
            token.Replace(".", " .", StringComparison.Ordinal),
            new string('a', 20_000),
        })
        {
            await RefusedAsync(other);
        }

        // Names twice, something after the object, no object at all: all with a right signature.
        await RefusedAsync(SignText(header[..^1] + ",\"alg\":\"ES256\"}", payload));
        await RefusedAsync(SignText(header, payload[..^1] + ",\"sub\":\"another\"}"));
        await RefusedAsync(SignText(header + "{}", payload));
        await RefusedAsync(SignText(header, payload + "x"));
        await RefusedAsync(SignText(header, "[]"));
        await RefusedAsync(SignText("\"text\"", payload));
        await RefusedAsync(SignText(header, payload[..^1] + ",\"jti\\ud800\":1}"));
    }

    [Fact]
    public async Task A_key_that_was_replaced_unreadable_is_told_and_audited()
    {
        using var root = new TemporaryFolder();
        var file = Path.Combine(root.Path, "App_Data", "keys", "jwt-signing-key.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "bm90IGEga2V5", TestContext.Current.CancellationToken);
        var (log, audit) = await MonitorAsync(new JwtOptions(), root, TimeSpan.Zero);

        Assert.Contains(log, static m => m.Contains("SigningKeyPath is not set", StringComparison.Ordinal));
        Assert.Equal(["auth.signing-key-replaced"], audit);

        // The next start reads the new key; a year later its age is told.
        (log, audit) = await MonitorAsync(new JwtOptions(), root, TimeSpan.FromDays(366));
        Assert.Contains(log, static m => m.Contains("SigningKeyLongestAge", StringComparison.Ordinal));
        Assert.Empty(audit);
    }

    [Fact]
    public async Task A_fresh_configured_key_is_nothing_to_tell()
    {
        var (log, audit) = await MonitorAsync(new JwtOptions { SigningKeyPath = Path.Combine(_folder.Path, "ec.pem") }, _folder, TimeSpan.Zero);

        Assert.Empty(log);
        Assert.Empty(audit);
    }

    /// <summary>
    /// Runs the check of a start (the folder's environment is not Development).
    /// </summary>
    /// <param name="options">The token options.</param>
    /// <param name="root">The content root.</param>
    /// <param name="later">How long after now the server starts.</param>
    /// <returns>What it logged and the actions it audited.</returns>
    private static async Task<(IReadOnlyList<string> Log, IReadOnlyList<string> Audit)> MonitorAsync(JwtOptions options, TemporaryFolder root, TimeSpan later)
    {
        var audit = new RecordingAudit();
        var logger = new RecordingLogger<JwtKeyMonitor>();
        using var key = new JwtSigningKey(Options.Create(options), root.Environment, Shared, NullLogger<JwtSigningKey>.Instance);
        await using var services = new ServiceCollection()
            .AddSingleton(key)
            .AddSingleton<IAuditLogger>(audit)
            .BuildServiceProvider();
        using var monitor = new JwtKeyMonitor(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(options),
            root.Environment,
            new FakeTimeProvider(DateTimeOffset.UtcNow + later),
            logger);
        await monitor.StartAsync(TestContext.Current.CancellationToken);
        await monitor.ExecuteTask!;
        return (logger.Messages, audit.Actions());
    }

    /// <summary>
    /// Writes the text a signature covers.
    /// </summary>
    /// <param name="header">The header's JSON.</param>
    /// <param name="payload">The payload's JSON.</param>
    /// <returns>The text.</returns>
    private static string Input(string header, string payload)
        => $"{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(header))}.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payload))}";

    /// <summary>
    /// Creates a token service.
    /// </summary>
    /// <param name="key">The signing key.</param>
    /// <returns>The service.</returns>
    private JwtTokenService NewService(JwtSigningKey key) => new(new JwtVerificationKeys(key), Options.Create(new JwtOptions()), Options.Create(new IdentityOptions()), _clock, key);

    /// <summary>
    /// Loads a signing key from a PEM text.
    /// </summary>
    /// <param name="name">The name of the file.</param>
    /// <param name="pem">The text.</param>
    /// <param name="verificationPaths">The files of further accepted keys.</param>
    /// <returns>The key.</returns>
    private JwtSigningKey NewKey(string name, string pem, params string[] verificationPaths)
    {
        var path = Path.Combine(_folder.Path, name);
        File.WriteAllText(path, pem);
        return new JwtSigningKey(
            Options.Create(new JwtOptions { SigningKeyPath = path, VerificationKeyPaths = [.. verificationPaths] }),
            _folder.Environment,
            Shared,
            NullLogger<JwtSigningKey>.Instance);
    }

    /// <summary>
    /// The header the cabinet writes.
    /// </summary>
    /// <returns>The header.</returns>
    private JsonObject Header() => new() { ["alg"] = "ES256", ["typ"] = "at+jwt", ["kid"] = _key.SecurityKey.KeyId };

    /// <summary>
    /// The payload the cabinet writes.
    /// </summary>
    /// <returns>The payload.</returns>
    private JsonObject Payload() => new()
    {
        ["iss"] = "urn:odc",
        ["aud"] = "urn:odc:web",
        ["sub"] = "0199f0a0-0000-7000-8000-000000000001",
        ["client_id"] = "odc-web",
        ["jti"] = "b1946ac92492d2347c6235b4d2611184",
        ["iat"] = Now,
        ["nbf"] = Now,
        ["exp"] = Now + 300,
        ["auth_time"] = Now,
        ["amr"] = new JsonArray("mfa"),
        ["sid"] = "0199f0a0-0000-7000-8000-000000000002",
    };

    /// <summary>
    /// Signs a token with ECDSA, whatever its header says.
    /// </summary>
    /// <param name="header">The header.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="key">The key (the server's when left out).</param>
    /// <returns>The token.</returns>
    private string Sign(JsonObject header, JsonObject payload, ECDsa? key = null) => SignText(header.ToJsonString(), payload.ToJsonString(), key);

    /// <summary>
    /// Signs the texts of a header and a payload with ECDSA.
    /// </summary>
    /// <param name="header">The header's text.</param>
    /// <param name="payload">The payload's text.</param>
    /// <param name="key">The key (the server's when left out).</param>
    /// <returns>The token.</returns>
    private string SignText(string header, string payload, ECDsa? key = null)
    {
        var input = Input(header, payload);
        return $"{input}.{Base64Url.EncodeToString((key ?? _ecdsa).SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256))}";
    }

    /// <summary>
    /// Checks that the server refuses a token as a forged one, with a reason and without an exception.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>A task that completes after the check.</returns>
    private async Task RefusedAsync(string token)
    {
        var result = await _tokens.ValidateAccessTokenAsync(token);
        Assert.False(result.IsValid);
        Assert.NotNull(result.Exception);
        Assert.IsNotType<SecurityTokenExpiredException>(result.Exception, exactMatch: false);
    }
}
