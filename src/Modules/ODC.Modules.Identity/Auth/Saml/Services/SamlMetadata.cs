using System.Globalization;
using System.Text;
using System.Xml;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Saml.Queries.ReadSamlMetadata;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// Reads the metadata of a provider to fill the form of its settings, and writes the cabinet's own (SAML 2.0 Metadata). What is
/// read is only shown: the administrator compares the certificates with the provider's page and saves them, so the signature of
/// the document, which nobody here could trust, is not asked for.
/// </summary>
internal static class SamlMetadata
{
    /// <summary>
    /// The code of the refusal of a document that cannot be used.
    /// </summary>
    public const string UnreadableCode = "saml_metadata";

    /// <summary>
    /// Reads what a provider tells of itself.
    /// </summary>
    /// <param name="text">The document.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The settings, or the refusal.</returns>
    public static Result<SamlMetadataDto> Read(string text, DateTimeOffset now)
    {
        if (SamlXml.Read(text.Trim().TrimStart('\uFEFF'))?.DocumentElement is not { } entity || !SamlXml.Is(entity, "EntityDescriptor", SamlNames.Metadata))
        {
            return Error.Validation(Texts.T("Це не метадані одного провайдера SAML 2.0: потрібен документ XML з елементом EntityDescriptor."), UnreadableCode);
        }

        var roles = SamlXml.Children(entity, "IDPSSODescriptor", SamlNames.Metadata).FindAll(static r => r.GetAttribute("protocolSupportEnumeration").Split(' ').Contains(SamlNames.Protocol, StringComparer.Ordinal));
        if (roles is not [var role] || entity.GetAttribute("entityID") is not { Length: > 0 and <= ProviderAddress.MaxLength } name)
        {
            return Error.Validation(Texts.T("У метаданих немає провайдера входу SAML 2.0 (IDPSSODescriptor). Можливо, це метадані сервісу, а не провайдера."), UnreadableCode);
        }

        if (HasEnded(entity, now) || HasEnded(role, now))
        {
            return Error.Validation(Texts.T("Строк дії цих метаданих минув. Завантажте в провайдера нові."), UnreadableCode);
        }

        var address = SamlXml.Children(role, "SingleSignOnService", SamlNames.Metadata).Find(static s => s.GetAttribute("Binding") == SamlNames.RedirectBinding)?.GetAttribute("Location");
        if (address is not { Length: > 0 and <= ProviderAddress.MaxLength })
        {
            return Error.Validation(Texts.T("У метаданих немає адреси входу з прив'язкою HTTP-Redirect, а інших кабінет не підтримує."), UnreadableCode);
        }

        // A key without a use is for both; one for encryption signs nothing.
        var certificates = SamlXml.Children(role, "KeyDescriptor", SamlNames.Metadata)
            .Where(static k => k.GetAttribute("use") is "" or "signing")
            .SelectMany(static k => k.GetElementsByTagName("X509Certificate", SamlNames.Signature).OfType<XmlElement>())
            .Select(static c => SamlXml.TextOf(c) ?? string.Empty);
        var described = SamlCertificateDto.Of(certificates).DistinctBy(static c => c.Thumbprint, StringComparer.Ordinal).Take(SamlSettings.MaxCertificates).ToList();
        return described.Count == 0
            ? Error.Validation(Texts.T("У метаданих немає сертифіката підпису провайдера."), UnreadableCode)
            : new SamlMetadataDto(name, address, described, role.GetAttribute("WantAuthnRequestsSigned") is "true" or "1");
    }

    /// <summary>
    /// Writes the cabinet's metadata for the providers.
    /// </summary>
    /// <param name="service">What the cabinet is called.</param>
    /// <returns>The XML.</returns>
    public static string Write(SamlServiceDto service)
    {
        var text = new StringBuilder();
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true }))
        {
            writer.WriteStartElement("md", "EntityDescriptor", SamlNames.Metadata);
            writer.WriteAttributeString("entityID", service.EntityId);
            writer.WriteStartElement("md", "SPSSODescriptor", SamlNames.Metadata);
            writer.WriteAttributeString("protocolSupportEnumeration", SamlNames.Protocol);
            writer.WriteAttributeString("AuthnRequestsSigned", "false");
            writer.WriteAttributeString("WantAssertionsSigned", "true");
            writer.WriteElementString("md", "NameIDFormat", SamlNames.Metadata, SamlNames.PersistentNameId);
            writer.WriteElementString("md", "NameIDFormat", SamlNames.Metadata, SamlNames.EmailNameId);
            writer.WriteStartElement("md", "AssertionConsumerService", SamlNames.Metadata);
            writer.WriteAttributeString("Binding", SamlNames.PostBinding);
            writer.WriteAttributeString("Location", service.AcsUrl);
            writer.WriteAttributeString("index", "0");
            writer.WriteAttributeString("isDefault", "true");
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        return text.ToString();
    }

    /// <summary>
    /// Whether the document says that it is over.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The result.</returns>
    private static bool HasEnded(XmlElement element, DateTimeOffset now)
        => DateTimeOffset.TryParse(element.GetAttribute("validUntil"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var end) && end <= now;
}
