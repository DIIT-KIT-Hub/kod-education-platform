using Microsoft.IdentityModel.Tokens;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// A public key a provider signs its tokens with.
/// </summary>
/// <param name="Id">Its identifier (<c>kid</c>), if it has one.</param>
/// <param name="Algorithm">The one algorithm it is for, if the provider names it.</param>
/// <param name="IsRsa">Whether it is an RSA key; else one of the curve P-256.</param>
/// <param name="Key">The key.</param>
internal sealed record SsoKey(string? Id, string? Algorithm, bool IsRsa, SecurityKey Key)
{
    /// <summary>
    /// Whether a token signed with an algorithm may name this key: an RSA key makes no ES256 signature, an elliptic one no
    /// RS256, and no key makes any other.
    /// </summary>
    /// <param name="algorithm">The algorithm of the token.</param>
    /// <returns>The result.</returns>
    public bool Makes(string algorithm)
    {
        var fits = algorithm switch
        {
            SecurityAlgorithms.RsaSha256 or SecurityAlgorithms.RsaSsaPssSha256 => IsRsa,
            SecurityAlgorithms.EcdsaSha256 => !IsRsa,
            _ => false,
        };
        return fits && (Algorithm is null || Algorithm == algorithm);
    }
}
