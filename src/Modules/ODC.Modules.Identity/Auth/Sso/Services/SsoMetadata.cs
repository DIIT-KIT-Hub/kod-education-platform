namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// What a provider's discovery document and its keys tell.
/// </summary>
/// <param name="Issuer">The issuer, the very one the cabinet asked.</param>
/// <param name="AuthorizationEndpoint">Where the person is sent.</param>
/// <param name="TokenEndpoint">Where the code is exchanged.</param>
/// <param name="KeysEndpoint">Where the keys are.</param>
/// <param name="SecretInHeader">Whether the client secret goes in the <c>Authorization</c> header; else in the body.</param>
/// <param name="NamesIssuer">Whether every answer of the provider names its issuer (RFC 9207).</param>
/// <param name="Keys">The keys.</param>
internal sealed record SsoMetadata(
    string Issuer,
    Uri AuthorizationEndpoint,
    Uri TokenEndpoint,
    Uri KeysEndpoint,
    bool SecretInHeader,
    bool NamesIssuer,
    IReadOnlyList<SsoKey> Keys);
