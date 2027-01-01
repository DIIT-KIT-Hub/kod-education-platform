namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// What the browser keeps, encrypted, between the way to the provider and the way back.
/// </summary>
/// <param name="Id">The identifier the ceremony is used up by.</param>
/// <param name="ProviderId">The provider the person was sent to.</param>
/// <param name="State">The <c>state</c> the answer must carry.</param>
/// <param name="Nonce">The <c>nonce</c> the token must carry; of a SAML provider the random part of the identifier of the
/// request, which its answer must name.</param>
/// <param name="Verifier">The PKCE verifier.</param>
/// <param name="IssuedAt">When it began (seconds since 1970).</param>
/// <param name="ReturnUrl">The page the person wanted, for the client alone.</param>
/// <param name="RememberMe">Whether they asked to stay signed in, for the client alone.</param>
internal sealed record SsoCeremony(
    string Id,
    Guid ProviderId,
    string State,
    string Nonce,
    string Verifier,
    long IssuedAt,
    string? ReturnUrl,
    bool RememberMe);
