using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.UnitTests.Infrastructure.Identity;

/// <summary>
/// A process beside an authentication server: it checks tokens with the public half of the key and can issue none.
/// </summary>
public sealed class JwtVerifyOnlyTests : IDisposable
{
    /// <summary>
    /// The content root.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

    /// <inheritdoc />
    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task The_public_half_checks_the_tokens_of_the_private_key_and_those_of_no_other()
    {
        WriteKey("signing");
        WriteKey("another");
        using var signing = SigningKey("signing.pem");
        using var another = SigningKey("another.pem");
        using var keys = PublicKeys("signing.pub");
        var web = Service(keys, signingKey: null);

        Assert.Equal(signing.SecurityKey.KeyId, Assert.Single(keys.Keys).KeyId);
        Assert.True((await web.ValidateAccessTokenAsync(Issue(signing))).IsValid);
        Assert.False((await web.ValidateAccessTokenAsync(Issue(another))).IsValid);
    }

    [Fact]
    public void Without_the_signing_key_no_token_is_issued()
    {
        WriteKey("signing");
        using var keys = PublicKeys("signing.pub");
        var web = Service(keys, signingKey: null);

        Assert.False(web.CanIssue);
        Assert.Throws<InvalidOperationException>(() => web.IssueAccessToken(Claims(), SignIn(), _clock.GetUtcNow().AddHours(1), _clock.GetUtcNow()));
    }

    [Fact]
    public void A_public_key_alone_is_accepted_for_a_process_that_only_checks()
    {
        WriteKey("signing");

        Assert.Null(JwtKeyFile.FindPublicOnlyProblem(new JwtOptions { VerificationKeyPaths = ["signing.pub"] }, _folder.Path));
    }

    [Fact]
    public void A_private_key_a_missing_file_no_file_and_no_key_are_refused()
    {
        WriteKey("signing");
        File.WriteAllText(Path.Combine(_folder.Path, "text.pub"), "no key");

        Assert.Contains("private key", Problem("signing.pub", "signing.pem"), StringComparison.Ordinal);
        Assert.Contains("missing.pub", Problem("missing.pub"), StringComparison.Ordinal);
        Assert.Contains("text.pub", Problem("text.pub"), StringComparison.Ordinal);
        Assert.Contains("VerificationKeyPaths", Problem(), StringComparison.Ordinal);
        Assert.Contains("VerificationKeyPaths", Problem(" "), StringComparison.Ordinal);
    }

    /// <summary>
    /// The claims of a person.
    /// </summary>
    /// <returns>The claims.</returns>
    private static List<Claim> Claims() => [new(AppClaimTypes.Subject, Guid.CreateVersion7().ToString()), new(AppClaimTypes.Permission, "documents.view")];

    /// <summary>
    /// Finds what is wrong with the files of a web process.
    /// </summary>
    /// <param name="paths">The files.</param>
    /// <returns>The problem.</returns>
    private string? Problem(params string[] paths) => JwtKeyFile.FindPublicOnlyProblem(new JwtOptions { VerificationKeyPaths = [.. paths] }, _folder.Path);

    /// <summary>
    /// Writes a key and its public half.
    /// </summary>
    /// <param name="name">The name of the files without the extension.</param>
    private void WriteKey(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Write($"{name}.pem", key.ExportPkcs8PrivateKeyPem());
        Write($"{name}.pub", key.ExportSubjectPublicKeyInfoPem());
    }

    /// <summary>
    /// Writes a file only its owner may change.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="content">Its content.</param>
    private void Write(string name, string content)
    {
        var path = Path.Combine(_folder.Path, name);
        File.WriteAllText(path, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>
    /// Loads the key of an authentication server.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The key.</returns>
    private JwtSigningKey SigningKey(string path)
        => new(Options.Create(new JwtOptions { SigningKeyPath = path }), _folder.Environment, new EphemeralDataProtectionProvider(), NullLogger<JwtSigningKey>.Instance);

    /// <summary>
    /// Loads the keys of a web process.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The keys.</returns>
    private JwtVerificationKeys PublicKeys(string path) => new(Options.Create(new JwtOptions { VerificationKeyPaths = [path] }), _folder.Environment);

    /// <summary>
    /// Creates a token service.
    /// </summary>
    /// <param name="keys">The accepted keys.</param>
    /// <param name="signingKey">The signing key, if any.</param>
    /// <returns>The service.</returns>
    private JwtTokenService Service(JwtVerificationKeys keys, JwtSigningKey? signingKey)
        => new(keys, Options.Create(new JwtOptions()), Options.Create(new IdentityOptions { ClaimsIdentity = { UserIdClaimType = AppClaimTypes.Subject } }), _clock, signingKey);

    /// <summary>
    /// A sign-in of now.
    /// </summary>
    /// <returns>The sign-in.</returns>
    private SignInContext SignIn() => new(Guid.CreateVersion7(), _clock.GetUtcNow(), "mfa", IsPersistent: false);

    /// <summary>
    /// Issues an access token.
    /// </summary>
    /// <param name="key">The signing key.</param>
    /// <returns>The token.</returns>
    private string Issue(JwtSigningKey key)
    {
        using var keys = new JwtVerificationKeys(key);
        return Service(keys, key).IssueAccessToken(Claims(), SignIn(), _clock.GetUtcNow().AddHours(1), _clock.GetUtcNow()).Token;
    }
}
