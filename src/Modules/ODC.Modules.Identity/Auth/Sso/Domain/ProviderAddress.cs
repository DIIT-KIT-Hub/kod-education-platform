using System.Net;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Identity.Auth.Sso.Domain;

/// <summary>
/// The rules of a provider's addresses, the issuer a person types and those its discovery document names: HTTPS to a
/// public DNS name. Whether the name resolves to a public address is checked at every connection.
/// </summary>
public static class ProviderAddress
{
    /// <summary>The longest address.</summary>
    public const int MaxLength = 500;

    /// <summary>
    /// The ports the cabinet connects to: the usual one of HTTPS and the usual one of Keycloak.
    /// </summary>
    private static readonly int[] Ports = [443, 8443];

    /// <summary>
    /// The endings of names that live only inside a network.
    /// </summary>
    private static readonly string[] PrivateEndings = [".local", ".localhost", ".internal", ".intranet", ".lan", ".home", ".corp", ".home.arpa"];

    /// <summary>
    /// Reads an issuer a person typed. It is kept as typed: a token must name it character by character (OpenID Connect
    /// Core §3.1.3.7), a slash at its end included.
    /// </summary>
    /// <param name="value">The address.</param>
    /// <returns>The issuer.</returns>
    /// <exception cref="DomainException">The address breaks a rule.</exception>
    public static string NormalizeIssuer(string? value)
    {
        var text = Guard.Text(value, MaxLength, "Адреса провайдера (issuer)");
        return Find(text) is { Query.Length: 0 } uri && (uri.AbsoluteUri == text || uri.AbsoluteUri == text + "/")
            ? text
            : throw new DomainException(Texts.T("Вкажіть адресу провайдера (issuer), що починається з https:// і містить доменне ім'я, доступне з інтернету, — точно так, як її подає провайдер, без параметрів."));
    }

    /// <summary>
    /// Reads the entity ID of a SAML provider: a name, usually written as an address or a URN, which nobody connects to. It is
    /// kept as typed: an assertion must name it character by character.
    /// </summary>
    /// <param name="value">The entity ID as it was typed.</param>
    /// <returns>The entity ID without the white space around it.</returns>
    /// <exception cref="DomainException">It breaks a rule.</exception>
    public static string NormalizeEntityId(string? value)
    {
        var text = Guard.Text(value, MaxLength, "Ідентифікатор провайдера (entity ID)");
        return text.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c))
            ? throw new DomainException(Texts.T("Ідентифікатор провайдера (entity ID) не може містити пробілів. Скопіюйте його точно так, як його подає провайдер."))
            : text;
    }

    /// <summary>
    /// Reads an address only the browser of a person goes to, never the server: so a name or a port of a private network is fine.
    /// </summary>
    /// <param name="value">The address as it was typed.</param>
    /// <returns>The address without the white space around it.</returns>
    /// <exception cref="DomainException">The address breaks a rule.</exception>
    public static string NormalizeBrowserAddress(string? value)
    {
        var text = Guard.Text(value, MaxLength, "Адреса входу (SSO URL)");
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 && uri.AbsoluteUri.Length <= MaxLength
            ? uri.AbsoluteUri
            : throw new DomainException(Texts.T("Вкажіть адресу входу провайдера (SSO URL), що починається з https://."));
    }

    /// <summary>
    /// Reads an address when it keeps to the rules.
    /// </summary>
    /// <param name="value">The address.</param>
    /// <returns>The address, or <see langword="null"/>.</returns>
    public static Uri? Find(string? value)
    {
        if (value is not { Length: > 0 and <= MaxLength } || !Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var keeps = uri.Scheme == Uri.UriSchemeHttps
            && uri.UserInfo.Length == 0
            && uri.Fragment.Length == 0
            && Ports.Contains(uri.Port)
            && IsPublicName(uri);
        return keeps ? uri : null;
    }

    /// <summary>
    /// Whether the host is a DNS name of the Internet, by its form.
    /// </summary>
    /// <param name="uri">The address.</param>
    /// <returns>The result.</returns>
    private static bool IsPublicName(Uri uri)
    {
        var host = uri.IdnHost.TrimEnd('.');
        return uri.HostNameType == UriHostNameType.Dns
            && !IPAddress.TryParse(host, out _)
            && host.Contains('.', StringComparison.Ordinal)
            && !Array.Exists(PrivateEndings, ending => host.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
    }
}
