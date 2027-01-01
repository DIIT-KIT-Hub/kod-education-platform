using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// Checks the answer a provider proves a person with (SAML 2.0 Core, and the Web Browser SSO profile §4.1.4). In this order:
/// <list type="number">
/// <item><description>the XML keeps to the limits and has no document type (<see cref="SamlXml"/>);</description></item>
/// <item><description>it is a <c>Response</c> that says Success, with one assertion in the whole document, right under it, and nothing
/// encrypted: the cabinet gives nobody a key to encrypt for;</description></item>
/// <item><description>every identifier is the only one of its value, and a signature stands only right under the answer or the
/// assertion, one at each;</description></item>
/// <item><description>the answer or the assertion is signed, and every signature that is there is right
/// (<see cref="SamlSignatures"/>); from here on each of the two is read from its signed bytes where it has any;</description></item>
/// <item><description>the answer and the assertion name the provider, the cabinet's address, and the request of this browser:
/// an answer nobody asked for is refused;</description></item>
/// <item><description>the assertion is for the cabinet, at this moment, for whoever brings it;</description></item>
/// <item><description>the identifier of the person never changes, and the address is of a domain given to the provider.</description></item>
/// </list>
/// SAML has no word for an address the provider proved (<c>email_verified</c> of OpenID Connect). What stands for it: the
/// administrator of the platform gave the provider this very domain, and the account is linked only when its owner proved the
/// same address to the cabinet, or waits for its activation (<see cref="SsoAccounts"/>).
/// </summary>
/// <param name="time">The clock.</param>
internal sealed class SamlAssertions(TimeProvider time)
{
    /// <summary>
    /// The longest answer as it is posted: base64, with line breaks.
    /// </summary>
    public const int MaxEncodedLength = 384 * 1024;

    /// <summary>
    /// How far the clocks of the provider and the cabinet may differ.
    /// </summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Reads UTF-8 and nothing else.
    /// </summary>
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// The conditions the cabinet understands; the profile has an assertion with any other one refused (Core §2.5.1).
    /// </summary>
    private static readonly string[] KnownConditions = ["AudienceRestriction", "OneTimeUse", "ProxyRestriction"];

    /// <summary>
    /// Checks an answer.
    /// </summary>
    /// <param name="encoded">The answer as it was posted.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="requestId">The identifier of the request of this browser.</param>
    /// <param name="service">What the cabinet is called there.</param>
    /// <returns>Whom it proves, or why it was refused.</returns>
    public SamlCheck Check(string? encoded, IdentityProvider provider, string requestId, SamlServiceDto service)
    {
        if (Decode(encoded) is not { } text || SamlXml.Read(text)?.DocumentElement is not { } response)
        {
            return Refused("form");
        }

        if (FindFormProblem(response) is { } form)
        {
            return Refused(form);
        }

        // One and only one, as the form says.
        var assertion = SamlXml.Single(response, "Assertion", SamlNames.Assertion)!;
        var certificates = ReadCertificates(provider);
        try
        {
            var (signedResponse, signedAssertion) = (IsSigned(response), IsSigned(assertion));
            if (signedAssertion)
            {
                var check = SamlSignatures.Check(assertion, certificates);
                if (check.Element is not { } signed)
                {
                    return Refused(check.Problem ?? "signature");
                }

                assertion = signed;
            }

            if (signedResponse)
            {
                var check = SamlSignatures.Check(response, certificates);
                if (check.Element is not { } signed || SamlXml.Single(signed, "Assertion", SamlNames.Assertion) is not { } covered)
                {
                    return Refused(check.Problem ?? "signature");
                }

                response = signed;
                assertion = signedAssertion ? assertion : covered;
            }

            return (FindResponseProblem(response, provider, requestId, service, signedResponse) ?? FindAssertionProblem(assertion, provider, requestId, service)) is { } problem
                ? Refused(problem)
                : ReadIdentity(assertion, provider, service);
        }
        finally
        {
            certificates.ForEach(static c => c.Dispose());
        }
    }

    /// <summary>
    /// The outcome of a refused answer.
    /// </summary>
    /// <param name="problem">Why.</param>
    /// <returns>The outcome.</returns>
    private static SamlCheck Refused(string problem) => new(null, null, problem);

    /// <summary>
    /// Decodes an answer.
    /// </summary>
    /// <param name="encoded">The base64.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? Decode(string? encoded)
    {
        if (encoded is not { Length: > 0 and <= MaxEncodedLength })
        {
            return null;
        }

        try
        {
            return Utf8.GetString(Convert.FromBase64String(encoded)).TrimStart('\uFEFF');
        }
        catch (Exception exception) when (exception is FormatException or DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether an element carries a signature.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The result.</returns>
    private static bool IsSigned(XmlElement element) => SamlXml.Children(element, "Signature", SamlNames.Signature).Count > 0;

    /// <summary>
    /// Checks the form of the whole document before any signature: whatever another reader could take for the assertion, the
    /// signature or the signed element is refused, not skipped.
    /// </summary>
    /// <param name="response">The root.</param>
    /// <returns>What is wrong, or <see langword="null"/>.</returns>
    private static string? FindFormProblem(XmlElement response)
    {
        if (!SamlXml.Is(response, "Response", SamlNames.Protocol) || response.GetAttribute("Version") != SamlNames.Version)
        {
            return "form";
        }

        var elements = response.OwnerDocument.GetElementsByTagName("*").OfType<XmlElement>().ToList();
        if (!HaveUniqueIdentifiers(elements))
        {
            return "identifiers";
        }

        if (elements.Exists(static e => e.NamespaceURI == SamlNames.Encryption || (e.NamespaceURI == SamlNames.Assertion && e.LocalName.StartsWith("Encrypted", StringComparison.Ordinal))))
        {
            return "encrypted";
        }

        if (SamlXml.Single(SamlXml.Single(response, "Status", SamlNames.Protocol), "StatusCode", SamlNames.Protocol)?.GetAttribute("Value") != SamlNames.Success)
        {
            return "status";
        }

        if (elements.FindAll(static e => SamlXml.Is(e, "Assertion", SamlNames.Assertion)) is not [var assertion] || assertion.ParentNode != response)
        {
            return "assertions";
        }

        var signatures = elements.FindAll(static e => SamlXml.Is(e, "Signature", SamlNames.Signature));
        if (signatures.Count == 0)
        {
            return "unsigned";
        }

        var areInPlace = signatures.TrueForAll(s => s.ParentNode == response || s.ParentNode == assertion)
            && signatures.Select(static s => s.ParentNode).Distinct().Count() == signatures.Count;
        return areInPlace ? null : "signature-place";
    }

    /// <summary>
    /// Whether no two elements have the same identifier, however the attribute is written.
    /// </summary>
    /// <param name="elements">The elements.</param>
    /// <returns>The result.</returns>
    private static bool HaveUniqueIdentifiers(List<XmlElement> elements)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        return elements
            .SelectMany(static e => e.Attributes.OfType<XmlAttribute>())
            .Where(static a => a.NamespaceURI != SamlNames.Xmlns && a.LocalName.Equals("ID", StringComparison.OrdinalIgnoreCase))
            .All(a => known.Add(a.Value));
    }

    /// <summary>
    /// Whether an issuer names the provider.
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <param name="provider">The provider.</param>
    /// <returns>The result.</returns>
    private static bool IsIssuer(XmlElement? issuer, IdentityProvider provider)
        => issuer is not null && issuer.GetAttribute("Format") is "" or SamlNames.EntityNameId && SamlXml.TextOf(issuer) == provider.Issuer;

    /// <summary>
    /// Checks the answer around the assertion.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="requestId">The identifier of the request.</param>
    /// <param name="service">What the cabinet is called.</param>
    /// <param name="isSigned">Whether the answer itself is signed: then it must name its destination (Bindings §3.5.5.2).</param>
    /// <returns>What is wrong, or <see langword="null"/>.</returns>
    private static string? FindResponseProblem(XmlElement response, IdentityProvider provider, string requestId, SamlServiceDto service, bool isSigned)
    {
        if (response.GetAttribute("InResponseTo") != requestId)
        {
            return "in-response-to";
        }

        if ((isSigned || response.HasAttribute("Destination")) && response.GetAttribute("Destination") != service.AcsUrl)
        {
            return "destination";
        }

        // The answer may leave its issuer out; the assertion never does.
        var issuers = SamlXml.Children(response, "Issuer", SamlNames.Assertion);
        return issuers.Count == 0 || (issuers.Count == 1 && IsIssuer(issuers[0], provider)) ? null : "issuer";
    }

    /// <summary>
    /// Whether an assertion is meant for the cabinet: every restriction names it, and there is one at least.
    /// </summary>
    /// <param name="conditions">The conditions.</param>
    /// <param name="service">What the cabinet is called.</param>
    /// <returns>The result.</returns>
    private static bool IsForCabinet(XmlElement conditions, SamlServiceDto service)
    {
        var restrictions = SamlXml.Children(conditions, "AudienceRestriction", SamlNames.Assertion);
        return restrictions.Count > 0
            && restrictions.TrueForAll(r => SamlXml.Children(r, "Audience", SamlNames.Assertion).Exists(a => SamlXml.TextOf(a) == service.EntityId));
    }

    /// <summary>
    /// Reads whom the checked assertion names.
    /// </summary>
    /// <param name="assertion">The assertion.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="service">What the cabinet is called.</param>
    /// <returns>The person, or why the assertion does not prove one.</returns>
    private static SamlCheck ReadIdentity(XmlElement assertion, IdentityProvider provider, SamlServiceDto service)
    {
        var name = SamlXml.Single(SamlXml.Single(assertion, "Subject", SamlNames.Assertion), "NameID", SamlNames.Assertion);
        var subject = provider.SamlSubjectAttribute is { } identifier ? FindAttribute(assertion, identifier) : FindPersistentName(name, provider, service);
        if (subject is not { Length: <= SsoTokens.SubjectMaxLength })
        {
            return Refused("subject");
        }

        var address = provider.SamlEmailAttribute is { } attribute
            ? FindAttribute(assertion, attribute)
            : SamlXml.TextOf(name?.GetAttribute("Format") == SamlNames.EmailNameId ? name : null);
        if (EmailAddress.Normalize(address) is not { } email)
        {
            return Refused("email");
        }

        return provider.VouchesFor(email) ? new SamlCheck(new SsoIdentity(subject, email), assertion.GetAttribute("ID"), null) : Refused("domain");
    }

    /// <summary>
    /// Reads a persistent identifier. Another format is none: an address moves to another person, a transient identifier is made
    /// anew every time, and of an unspecified one nobody knows. One made for another party is not the cabinet's (Core §8.3.7).
    /// </summary>
    /// <param name="name">The <c>NameID</c>.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="service">What the cabinet is called.</param>
    /// <returns>The identifier, or <see langword="null"/>.</returns>
    private static string? FindPersistentName(XmlElement? name, IdentityProvider provider, SamlServiceDto service)
    {
        if (name?.GetAttribute("Format") != SamlNames.PersistentNameId)
        {
            return null;
        }

        var isOurs = (!name.HasAttribute("NameQualifier") || name.GetAttribute("NameQualifier") == provider.Issuer)
            && (!name.HasAttribute("SPNameQualifier") || name.GetAttribute("SPNameQualifier") == service.EntityId);
        return isOurs ? SamlXml.TextOf(name) : null;
    }

    /// <summary>
    /// Reads an attribute of the person. Two of one name, or one of several values, name nobody: which of them counts would be a
    /// guess.
    /// </summary>
    /// <param name="assertion">The assertion.</param>
    /// <param name="name">The name of the attribute, character by character.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    private static string? FindAttribute(XmlElement assertion, string name)
    {
        var found = SamlXml.Children(assertion, "AttributeStatement", SamlNames.Assertion)
            .SelectMany(static s => SamlXml.Children(s, "Attribute", SamlNames.Assertion))
            .Where(a => a.GetAttribute("Name") == name)
            .ToList();
        return found is [var only] ? SamlXml.TextOf(SamlXml.Single(only, "AttributeValue", SamlNames.Assertion)) : null;
    }

    /// <summary>
    /// Reads a moment.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="attribute">Its attribute.</param>
    /// <returns>The moment, or <see langword="null"/> when there is none or it cannot be read.</returns>
    private static DateTimeOffset? MomentOf(XmlElement element, string attribute)
        => DateTimeOffset.TryParse(element.GetAttribute(attribute), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var moment) ? moment : null;

    /// <summary>
    /// Checks the assertion itself.
    /// </summary>
    /// <param name="assertion">The assertion.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="requestId">The identifier of the request.</param>
    /// <param name="service">What the cabinet is called.</param>
    /// <returns>What is wrong, or <see langword="null"/>.</returns>
    private string? FindAssertionProblem(XmlElement assertion, IdentityProvider provider, string requestId, SamlServiceDto service)
    {
        if (assertion.GetAttribute("Version") != SamlNames.Version || assertion.GetAttribute("ID").Length == 0)
        {
            return "form";
        }

        if (!IsIssuer(SamlXml.Single(assertion, "Issuer", SamlNames.Assertion), provider))
        {
            return "issuer";
        }

        if (MomentOf(assertion, "IssueInstant") is not { } issued || issued - ClockSkew > time.GetUtcNow())
        {
            return "issue-instant";
        }

        if (SamlXml.Single(assertion, "Conditions", SamlNames.Assertion) is not { } conditions
            || SamlXml.Children(conditions).Exists(static c => c.NamespaceURI != SamlNames.Assertion || !KnownConditions.Contains(c.LocalName, StringComparer.Ordinal)))
        {
            return "conditions";
        }

        if (!IsInForce(conditions, "NotBefore", "NotOnOrAfter"))
        {
            return "time";
        }

        if (!IsForCabinet(conditions, service))
        {
            return "audience";
        }

        if (!IsConfirmed(assertion, requestId, service))
        {
            return "confirmation";
        }

        // The profile asks for a statement that the person signed in, not only for what is known of them.
        var statements = SamlXml.Children(assertion, "AuthnStatement", SamlNames.Assertion);
        return statements.Count > 0 && statements.TrueForAll(s => IsInForce(s, null, "SessionNotOnOrAfter")) ? null : "authentication";
    }

    /// <summary>
    /// Whether the assertion is confirmed for whoever brings it, here, now and in answer to this very request.
    /// </summary>
    /// <param name="assertion">The assertion.</param>
    /// <param name="requestId">The identifier of the request.</param>
    /// <param name="service">What the cabinet is called.</param>
    /// <returns>The result.</returns>
    private bool IsConfirmed(XmlElement assertion, string requestId, SamlServiceDto service)
        => SamlXml.Single(assertion, "Subject", SamlNames.Assertion) is { } subject
            && SamlXml.Children(subject, "SubjectConfirmation", SamlNames.Assertion).Exists(confirmation =>
                confirmation.GetAttribute("Method") == SamlNames.Bearer
                && SamlXml.Single(confirmation, "SubjectConfirmationData", SamlNames.Assertion) is { } data
                && data.GetAttribute("Recipient") == service.AcsUrl
                && data.GetAttribute("InResponseTo") == requestId
                && data.HasAttribute("NotOnOrAfter")
                && IsInForce(data, "NotBefore", "NotOnOrAfter"));

    /// <summary>
    /// Whether the moment is within the bounds an element gives; a bound that is there and cannot be read holds nothing.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="from">The attribute of the beginning, if the element has one.</param>
    /// <param name="until">The attribute of the end.</param>
    /// <returns>The result.</returns>
    private bool IsInForce(XmlElement element, string? from, string until)
    {
        var now = time.GetUtcNow();
        if (from is not null && element.HasAttribute(from) && (MomentOf(element, from) is not { } begins || begins - ClockSkew > now))
        {
            return false;
        }

        return !element.HasAttribute(until) || (MomentOf(element, until) is { } ends && ends + ClockSkew > now);
    }

    /// <summary>
    /// Reads the pinned certificates of a provider that are in force.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <returns>The certificates, which the caller disposes of.</returns>
    private List<X509Certificate2> ReadCertificates(IdentityProvider provider)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var certificates = new List<X509Certificate2>();
        foreach (var content in provider.ListSamlCertificates())
        {
            if (SamlCertificate.Find(content) is not { } certificate)
            {
                continue;
            }

            if (certificate.NotBefore.ToUniversalTime() <= now && now < certificate.NotAfter.ToUniversalTime())
            {
                certificates.Add(certificate);
            }
            else
            {
                certificate.Dispose();
            }
        }

        return certificates;
    }
}
