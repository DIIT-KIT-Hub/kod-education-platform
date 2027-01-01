using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Microsoft.AspNetCore.WebUtilities;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Services;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// Writes the request the browser takes to a provider (SAML 2.0 Core §3.4, Bindings §3.4). It is not signed: it asks for
/// nothing but a sign-in, names the one address the provider has for the cabinet, and whoever makes one up gains an answer no
/// browser of the cabinet waits for.
/// </summary>
internal static class SamlRequests
{
    /// <summary>
    /// The identifier of the request of a sign-in: its random 256 bits, as a name XML takes.
    /// </summary>
    /// <param name="ceremony">The sign-in.</param>
    /// <returns>The identifier.</returns>
    public static string IdOf(SsoCeremony ceremony) => "_" + ceremony.Nonce;

    /// <summary>
    /// Writes the address the browser goes to.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="ceremony">The sign-in.</param>
    /// <param name="service">What the cabinet is called.</param>
    /// <returns>The address with the request and the state.</returns>
    public static string AddressOf(IdentityProvider provider, SsoCeremony ceremony, SamlServiceDto service)
    {
        var query = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["SAMLRequest"] = Encode(Write(provider, ceremony, service)),
            ["RelayState"] = ceremony.State,
        };
        return QueryHelpers.AddQueryString(provider.SamlSsoUrl!, query);
    }

    /// <summary>
    /// Writes the request.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="ceremony">The sign-in.</param>
    /// <param name="service">What the cabinet is called.</param>
    /// <returns>The XML.</returns>
    private static string Write(IdentityProvider provider, SsoCeremony ceremony, SamlServiceDto service)
    {
        var text = new StringBuilder();
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            writer.WriteStartElement("samlp", "AuthnRequest", SamlNames.Protocol);
            writer.WriteAttributeString("ID", IdOf(ceremony));
            writer.WriteAttributeString("Version", SamlNames.Version);
            writer.WriteAttributeString("IssueInstant", DateTimeOffset.FromUnixTimeSeconds(ceremony.IssuedAt).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            writer.WriteAttributeString("Destination", provider.SamlSsoUrl);
            writer.WriteAttributeString("ProtocolBinding", SamlNames.PostBinding);
            writer.WriteAttributeString("AssertionConsumerServiceURL", service.AcsUrl);
            writer.WriteElementString("saml", "Issuer", SamlNames.Assertion, service.EntityId);

            // The name is asked for only when something is read from it: many providers refuse a format they do not have.
            if (provider.SamlSubjectAttribute is null || provider.SamlEmailAttribute is null)
            {
                writer.WriteStartElement("samlp", "NameIDPolicy", SamlNames.Protocol);
                writer.WriteAttributeString("Format", provider.SamlSubjectAttribute is null ? SamlNames.PersistentNameId : SamlNames.EmailNameId);
                writer.WriteAttributeString("AllowCreate", "true");
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        return text.ToString();
    }

    /// <summary>
    /// Encodes a request for the address: compressed without a header, then base64 (Bindings §3.4.4.1).
    /// </summary>
    /// <param name="request">The XML.</param>
    /// <returns>The text.</returns>
    private static string Encode(string request)
    {
        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(Encoding.UTF8.GetBytes(request));
        }

        return Convert.ToBase64String(compressed.ToArray());
    }
}
