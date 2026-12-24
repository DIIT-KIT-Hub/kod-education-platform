using ODC.Platform.Infrastructure.Identity.SignIn;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// JWT settings (section <c>Authentication:Jwt</c>). How long a sign-in lasts (the refresh token) is configured in
/// <see cref="SessionLifetimeOptions"/>.
/// </summary>
public sealed class JwtOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Authentication:Jwt";

    /// <summary>
    /// Gets or sets the issuer (<c>iss</c>) written into and required from every token.
    /// </summary>
    public string Issuer { get; set; } = "urn:odc";

    /// <summary>
    /// Gets or sets the audience (<c>aud</c>) of access tokens. Refresh and second-factor tokens get their own audiences
    /// derived from it, so no token is accepted for another purpose (RFC 8725 §3.12).
    /// </summary>
    public string Audience { get; set; } = "urn:odc:web";

    /// <summary>
    /// Gets or sets the lifetime of an access token (outside Development at most 15 minutes). It is how long new permissions
    /// of an organization's position and the photo or the language take to reach an already issued token, and the longest a
    /// SignalR connection outlives its sign-in; a request asks whether the sign-in stands (<see cref="SignInStandings"/>).
    /// Standards give no number (RFC 6819 §3.2: "minutes or hours"; RFC 9700 §4.14 and RFC 7009 §3: short-lived); 5 minutes
    /// is the shortest lifetime Okta and Amazon Cognito allow (their defaults: 1 hour), chosen because an access
    /// token in a cookie cannot be sender-constrained itself (RFC 9449 DPoP needs a header that page navigations do not send):
    /// a browser with a device key proves it at every renewal (W3C Device Bound Session Credentials), so a stolen access
    /// cookie is worth no more than what is left of these minutes.
    /// </summary>
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets how long the just-rotated refresh token is still accepted (outside Development at most a minute):
    /// requests a browser sent in parallel carry the same token, and the losers of the race get the current token instead of
    /// revoking the family (the "reuse interval" / "grace period" of Auth0 and Okta; 0 makes reuse detection strict). Within
    /// it nothing is rotated, and a request from another network or browser is reported to the owner.
    /// </summary>
    public TimeSpan RefreshTokenReuseInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the lifetime of the token that remembers the passed password step until the second factor.
    /// </summary>
    public TimeSpan TwoFactorTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets the tolerated clock difference when checking token lifetimes.
    /// </summary>
    public TimeSpan ClockSkew { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the PEM file with the private key that signs the tokens: ECDSA P-256 (ES256) or RSA of at least 2048
    /// bits (RS256); PKCS#8, optionally encrypted, SEC1 or PKCS#1. On Unix only its owner, the service's account, may read
    /// or write it, else the start is refused (<see cref="JwtKeyFile"/>). When empty, a P-256 key is generated on first start and kept in <c>App_Data/keys</c> encrypted with
    /// Data Protection; several servers must share a file or a <see cref="HardwareKey"/>
    /// (<c>Organizations:Servers</c> above 1 without either stops the start). Replacing the key: <see cref="VerificationKeyPaths"/>.
    /// </summary>
    public string? SigningKeyPath { get; set; }

    /// <summary>
    /// Gets or sets the password of an encrypted PKCS#8 signing key.
    /// </summary>
    public string? SigningKeyPassword { get; set; }

    /// <summary>
    /// Gets or sets the signing key kept in an HSM, a TPM or a cloud's key service instead of a file: either this or
    /// <see cref="SigningKeyPath"/>, never both (the start is refused).
    /// </summary>
    public JwtHardwareKeyOptions HardwareKey { get; set; } = new();

    /// <summary>
    /// Gets or sets the PEM files with further public keys (ECDSA P-256 or RSA of at least 2048 bits) whose tokens are accepted, chosen by the token's
    /// <c>kid</c>, while the signing key is being replaced: the new key's public half goes here on every server first, then
    /// the new key becomes <see cref="SigningKeyPath"/> or <see cref="HardwareKey"/> and the former one's public half takes its place here, and once the
    /// tokens signed with it are over (<see cref="TwoFactorTokenLifetime"/>, the longest one) it is removed
    /// (<c>docs/DEPLOYMENT.md</c>). A private key is read too, but needs not be there. On Unix only the service's account or root may
    /// own such a file and write it, and one with a private key is nobody else's to read, else the start is refused (<see cref="JwtKeyFile"/>).
    /// </summary>
    public IList<string> VerificationKeyPaths { get; set; } = [];

    /// <summary>
    /// Gets or sets the longest age of the signing key's file (a key in hardware has none); a start with an older one warns (<see cref="JwtKeyMonitor"/>)
    /// and the operator replaces it (<c>docs/DEPLOYMENT.md</c>).
    /// </summary>
    public TimeSpan SigningKeyLongestAge { get; set; } = TimeSpan.FromDays(365);
}
