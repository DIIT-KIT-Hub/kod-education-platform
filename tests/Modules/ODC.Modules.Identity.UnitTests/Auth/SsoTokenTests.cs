using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// What a provider's token must be before it proves a person (OpenID Connect Core §3.1.3.7), the keys it is checked with and
/// the rules of a provider's settings.
/// </summary>
public sealed class SsoTokenTests : IDisposable
{
    /// <summary>
    /// The nonce of the sign-in.
    /// </summary>
    private const string Nonce = "nonce-of-this-browser";

    /// <summary>
    /// The person's address.
    /// </summary>
    private const string Email = "person@company.example";

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The provider.
    /// </summary>
    private readonly FakeIdentityProvider _server;

    /// <summary>
    /// What the cabinet knows of the provider.
    /// </summary>
    private readonly SsoDirectory _directory;

    /// <summary>
    /// The checked rules.
    /// </summary>
    private readonly SsoTokens _tokens;

    /// <summary>
    /// The provider's settings.
    /// </summary>
    private readonly IdentityProvider _provider = new("Компанія", FakeIdentityProvider.Issuer, FakeIdentityProvider.ClientId, ["company.example"], isEnabled: true);

    /// <summary>
    /// Initializes a new instance of the <see cref="SsoTokenTests"/> class.
    /// </summary>
    public SsoTokenTests()
    {
        _server = new FakeIdentityProvider(_clock);
        _directory = new SsoDirectory(new SsoClient(new Clients(_server), new LogThrottle(_clock), NullLogger<SsoClient>.Instance), _clock);
        _tokens = new SsoTokens(_directory, _clock);
    }

    /// <summary>
    /// Gets the claims that are wrong, with the name of the problem.
    /// </summary>
    public static TheoryData<string, string, string?> WrongClaims => new()
    {
        { "iss", "iss", "\"https://login.idp.example/\"" },
        { "aud", "aud", "\"another-client\"" },
        { "aud", "aud", "[\"odc-cabinet\",\"another-client\"]" },
        { "aud", "aud", "[]" },
        { "azp", "azp", "\"another-client\"" },
        { "exp", "signature", null },
        { "iat", "iat", null },
        { "iat", "iat", "9999999999" },
        { "nonce", "nonce", "\"another\"" },
        { "nonce", "nonce", null },
        { "sub", "sub", null },
        { "sub", "sub", "\"\"" },
        { "email", "email", null },
        { "email", "domain", "\"person@other.example\"" },
        { "email", "domain", "\"person@sub.company.example\"" },
        { "email_verified", "email_verified", null },
        { "email_verified", "email_verified", "false" },
        { "email_verified", "email_verified", "\"true\"" },
    };

    /// <inheritdoc />
    public void Dispose() => _server.Dispose();

    [Fact]
    public async Task A_good_token_proves_the_person_by_the_address_the_accounts_keep()
    {
        var check = await CheckAsync(_server.Sign(_server.Claims(Nonce, "subject-1", "Person@Company.Example")));

        Assert.Null(check.Problem);
        Assert.Equal(new SsoIdentity("subject-1", Email), check.Identity);
    }

    [Theory]
    [MemberData(nameof(WrongClaims))]
    public async Task A_token_with_a_wrong_claim_proves_nobody(string claim, string problem, string? value)
    {
        var claims = _server.Claims(Nonce, "subject-1", Email);
        claims.Remove(claim);
        if (value is not null)
        {
            claims[claim] = JsonNode.Parse(value);
        }

        var check = await CheckAsync(_server.Sign(claims));

        Assert.Null(check.Identity);

        // The library refuses an issuer, an audience or an end of its own before the cabinet names the claim.
        Assert.True(check.Problem == problem || check.Problem == "signature", check.Problem);
    }

    [Fact]
    public async Task A_token_for_another_audience_too_is_refused_though_the_cabinet_is_its_authorized_party()
    {
        var claims = _server.Claims(Nonce, "subject-1", Email);
        claims["aud"] = new JsonArray(FakeIdentityProvider.ClientId, "another-client");
        claims["azp"] = FakeIdentityProvider.ClientId;

        var check = await CheckAsync(_server.Sign(claims));

        Assert.Null(check.Identity);
        Assert.Equal("aud", check.Problem);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_token_for_the_cabinet_alone_is_accepted_as_a_text_and_as_a_list(bool list, bool party)
    {
        var claims = _server.Claims(Nonce, "subject-1", Email);
        if (list)
        {
            claims["aud"] = new JsonArray(FakeIdentityProvider.ClientId);
        }

        if (party)
        {
            claims["azp"] = FakeIdentityProvider.ClientId;
        }

        var check = await CheckAsync(_server.Sign(claims));

        Assert.Null(check.Problem);
        Assert.NotNull(check.Identity);
    }

    [Fact]
    public async Task A_token_is_accepted_a_minute_after_its_end_and_no_later()
    {
        var token = _server.Sign(_server.Claims(Nonce, "subject-1", Email));
        _clock.Advance(TimeSpan.FromSeconds(300 + 59));
        Assert.NotNull((await CheckAsync(token)).Identity);

        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Null((await CheckAsync(token)).Identity);
    }

    [Fact]
    public async Task Only_the_signature_of_the_providers_own_key_counts()
    {
        var claims = _server.Claims(Nonce, "subject-1", Email);
        var none = FakeIdentityProvider.Compose(new JsonObject { ["alg"] = "none" }, claims, static _ => []);
        Assert.Null((await CheckAsync(none)).Identity);

        // The public key as the secret of an HMAC.
        var secret = Encoding.UTF8.GetBytes(_server.PublicKeyPem);
        var hmac = FakeIdentityProvider.Compose(new JsonObject { ["alg"] = "HS256", ["kid"] = _server.KeyId }, claims, data => HMACSHA256.HashData(secret, data));
        Assert.Equal("alg", (await CheckAsync(hmac)).Problem);

        using var another = RSA.Create(2048);
        var forged = FakeIdentityProvider.Compose(
            new JsonObject { ["alg"] = "RS256", ["kid"] = _server.KeyId },
            claims,
            data => another.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        Assert.Equal("signature", (await CheckAsync(forged)).Problem);

        // The key is for RS256 alone, an access token is no proof, and nothing critical goes unread.
        Assert.Equal("kid", (await CheckAsync(_server.Sign(claims, static header => header["alg"] = "PS256"))).Problem);
        Assert.Equal("typ", (await CheckAsync(_server.Sign(claims, static header => header["typ"] = "at+jwt"))).Problem);
        Assert.Equal("alg", (await CheckAsync(_server.Sign(claims, static header => header["crit"] = new JsonArray("exp")))).Problem);
        Assert.Equal("form", (await CheckAsync("a.b")).Problem);
    }

    [Fact]
    public async Task A_new_key_of_the_provider_is_read_once_a_minute_at_most()
    {
        Assert.NotNull((await CheckAsync(_server.Sign(_server.Claims(Nonce, "subject-1", Email)))).Identity);
        Assert.Equal(1, _server.CountOf("/keys"));

        _server.RotateKey();
        var token = _server.Sign(_server.Claims(Nonce, "subject-1", Email));
        Assert.Equal("kid", (await CheckAsync(token)).Problem);
        Assert.Equal(1, _server.CountOf("/keys"));

        _clock.Advance(SsoDirectory.RefreshPause);
        Assert.NotNull((await CheckAsync(token)).Identity);
        Assert.Equal(2, _server.CountOf("/keys"));
    }

    [Fact]
    public async Task A_provider_whose_document_names_another_issuer_or_an_address_without_tls_is_not_used()
    {
        Assert.False(await _directory.CheckAsync(FakeIdentityProvider.MisnamedIssuer, TestContext.Current.CancellationToken));
        Assert.False(await _directory.CheckAsync(FakeIdentityProvider.PlainIssuer, TestContext.Current.CancellationToken));
        Assert.False(await _directory.CheckAsync("https://nobody.example", TestContext.Current.CancellationToken));
        Assert.True(await _directory.CheckAsync(FakeIdentityProvider.Issuer, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("http://login.company.example")]
    [InlineData("https://10.0.0.1")]
    [InlineData("https://keycloak")]
    [InlineData("https://keycloak.corp")]
    [InlineData("https://user@login.company.example")]
    [InlineData("https://login.company.example?tenant=1")]
    [InlineData("https://login.company.example:22")]
    [InlineData("login.company.example")]
    [InlineData("https://login.company.example/#part")]
    [InlineData("https://login.company.example/../realms")]
    public void An_issuer_is_an_https_address_of_a_public_name(string issuer)
        => Assert.Throws<DomainException>(() => ProviderAddress.NormalizeIssuer(issuer));

    [Theory]
    [InlineData("https://accounts.google.com")]
    [InlineData("https://login.microsoftonline.com/00000000-0000-0000-0000-000000000000/v2.0")]
    [InlineData("https://sso.company.example:8443/realms/main")]
    [InlineData("https://tenant.auth0.example/")]
    public void An_issuer_is_kept_as_it_was_typed(string issuer) => Assert.Equal(issuer, ProviderAddress.NormalizeIssuer(issuer));

    [Fact]
    public void Domains_are_kept_as_the_addresses_of_the_accounts_have_them()
    {
        var provider = new IdentityProvider("Пошта", FakeIdentityProvider.Issuer, "id", [" Company.Example ", "company.example", "пошта.укр"], isEnabled: true);

        Assert.Equal(["company.example", "xn--80a1acn3a.xn--j1amh"], provider.Domains.Select(static d => d.Domain).Order(StringComparer.Ordinal));
        Assert.True(provider.VouchesFor("a@company.example"));
        Assert.False(provider.VouchesFor("a@sub.company.example"));
        Assert.Throws<DomainException>(() => IdentityProviderDomain.Normalize("a@company.example"));
        Assert.Throws<DomainException>(() => IdentityProviderDomain.Normalize("company"));
        Assert.Throws<DomainException>(() => provider.Set("Пошта", FakeIdentityProvider.Issuer, "id", [], isEnabled: true));
    }

    [Fact]
    public void A_provider_keeps_its_kind_and_vouches_only_for_whole_addresses()
    {
        string[] domains = ["company.example"];
        var provider = new IdentityProvider("Пошта", FakeIdentityProvider.Issuer, "id", domains, isEnabled: true);
        var directory = new IdentityProvider("Каталог", "ldaps://DC1.company.example", "cn=odc", domains, isEnabled: true, new DirectorySettings("dc=company", DirectoryMailAttribute.Mail));

        Assert.Equal(("ldaps://dc1.company.example", "dc=company"), (directory.Issuer, directory.BaseDn));
        Assert.Throws<DomainException>(() => directory.Set("Каталог", FakeIdentityProvider.Issuer, "id", domains, isEnabled: true));
        Assert.Throws<DomainException>(() => directory.Set("Каталог", "dc1", "cn=odc", domains, isEnabled: true, new DirectorySettings("dc=company", DirectoryMailAttribute.Mail)));
        Assert.Throws<DomainException>(() => provider.Set("Пошта", FakeIdentityProvider.Issuer, "id", [.. Enumerable.Range(0, IdentityProvider.MaxDomains + 1).Select(static n => $"d{n}.example")], isEnabled: true));
        Assert.All(new[] { null, string.Empty, "company.example", "@company.example", "a@" }, address => Assert.False(provider.VouchesFor(address)));
    }

    /// <summary>
    /// Checks a token as the callback does.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The outcome.</returns>
    private async Task<SsoTokenCheck> CheckAsync(string token)
    {
        var metadata = await _directory.FindAsync(_provider.Issuer, TestContext.Current.CancellationToken);
        Assert.NotNull(metadata);
        return await _tokens.CheckAsync(token, _provider, metadata, Nonce, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Gives the cabinet HTTP clients that reach the fake provider.
    /// </summary>
    /// <param name="server">The provider.</param>
    private sealed class Clients(FakeIdentityProvider server) : IHttpClientFactory
    {
        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(server.Handler());
    }
}
