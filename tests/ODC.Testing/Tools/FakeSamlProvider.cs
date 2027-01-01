using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Web;
using System.Xml;

namespace ODC.Testing.Tools;

/// <summary>
/// A SAML 2.0 provider in the test's process: it reads the request a browser brings as a real one does, and writes the answer
/// its page would post. The signatures are made by .NET's own <see cref="SignedXml"/>, so the cabinet's reading is checked by
/// another hand; whatever stands in an answer can be changed before and after it is signed.
/// </summary>
public sealed class FakeSamlProvider : IDisposable
{
    /// <summary>The entity ID of the provider.</summary>
    public const string EntityId = "https://saml.idp.example/metadata";

    /// <summary>The address the browser takes the request to.</summary>
    public const string SsoUrl = "https://saml.idp.example/sso";

    /// <summary>The name of the attribute with the e-mail address.</summary>
    public const string EmailAttribute = "urn:oid:0.9.2342.19200300.100.1.3";

    /// <summary>The namespace of the messages.</summary>
    public const string Protocol = "urn:oasis:names:tc:SAML:2.0:protocol";

    /// <summary>The namespace of the assertions.</summary>
    public const string Assertion = "urn:oasis:names:tc:SAML:2.0:assertion";

    /// <summary>The digest of the signatures.</summary>
    private const string Sha256 = "http://www.w3.org/2001/04/xmlenc#sha256";

    /// <summary>The algorithm of the signatures.</summary>
    private const string RsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256";

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly TimeProvider _time;

    /// <summary>
    /// The key that signs.
    /// </summary>
    private readonly RSA _key = RSA.Create(2048);

    /// <summary>
    /// Initializes a new instance of the <see cref="FakeSamlProvider"/> class.
    /// </summary>
    /// <param name="time">The clock its answers are issued by.</param>
    public FakeSamlProvider(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
        Certificate = CertificateOf(new CertificateRequest("CN=Test SAML provider", _key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), time);
    }

    /// <summary>Gets the certificate the cabinet pins, in base64.</summary>
    public string Certificate { get; }

    /// <summary>
    /// Makes the certificate of a key.
    /// </summary>
    /// <param name="request">What it is made of.</param>
    /// <param name="time">The clock.</param>
    /// <returns>The certificate in base64, in force for a year.</returns>
    public static string CertificateOf(CertificateRequest request, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(time);
        var now = time.GetUtcNow();
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(1));
        return Convert.ToBase64String(certificate.RawData);
    }

    /// <summary>
    /// Reads the request of a browser.
    /// </summary>
    /// <param name="address">The address the cabinet sent it to.</param>
    /// <returns>The request.</returns>
    public static SamlAsked Read(string address)
    {
        var uri = new Uri(address);
        Assert.Equal(SsoUrl, uri.GetLeftPart(UriPartial.Path));
        var query = HttpUtility.ParseQueryString(uri.Query);
        using var inflated = new DeflateStream(new MemoryStream(Convert.FromBase64String(query["SAMLRequest"]!)), CompressionMode.Decompress);
        var document = new XmlDocument { XmlResolver = null };
        using var reader = XmlReader.Create(inflated);
        document.Load(reader);
        var request = document.DocumentElement!;
        Assert.Equal(("AuthnRequest", Protocol, "2.0", SsoUrl), (request.LocalName, request.NamespaceURI, request.GetAttribute("Version"), request.GetAttribute("Destination")));
        return new SamlAsked(
            request.GetAttribute("ID"),
            request.GetAttribute("AssertionConsumerServiceURL"),
            request.GetElementsByTagName("Issuer", Assertion)[0]!.InnerText,
            query["RelayState"]!,
            (request.GetElementsByTagName("NameIDPolicy", Protocol)[0] as XmlElement)?.GetAttribute("Format"));
    }

    /// <summary>
    /// Encodes an answer for the form the provider's page posts.
    /// </summary>
    /// <param name="xml">The answer.</param>
    /// <returns>The base64.</returns>
    public static string Encode(string xml) => Convert.ToBase64String(Encoding.UTF8.GetBytes(xml));

    /// <summary>
    /// Finds the one assertion of an answer.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The assertion.</returns>
    public static XmlElement AssertionOf(XmlDocument answer) => Find(answer, "Assertion", Assertion);

    /// <summary>
    /// Finds the first element of a name.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="name">The local name.</param>
    /// <param name="space">The namespace.</param>
    /// <returns>The element.</returns>
    public static XmlElement Find(XmlDocument answer, string name, string space = Assertion)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return Assert.IsType<XmlElement>(answer.GetElementsByTagName(name, space)[0]);
    }

    /// <summary>
    /// Signs an element of an answer, the signature standing where SAML has it: right after the issuer.
    /// </summary>
    /// <param name="element">The element, with its identifier.</param>
    /// <param name="key">The key.</param>
    /// <param name="method">The algorithm of the signature.</param>
    /// <param name="digest">The algorithm of the digest.</param>
    public static void Sign(XmlElement element, RSA key, string method = RsaSha256, string digest = Sha256)
    {
        ArgumentNullException.ThrowIfNull(element);
        var signed = new SignedXml(element) { SigningKey = key };
        signed.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
        signed.SignedInfo.SignatureMethod = method;
        var reference = new Reference("#" + element.GetAttribute("ID")) { DigestMethod = digest };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        reference.AddTransform(new XmlDsigExcC14NTransform());
        signed.AddReference(reference);
        signed.ComputeSignature();
        element.InsertAfter(element.OwnerDocument.ImportNode(signed.GetXml(), deep: true), element.FirstChild);
    }

    /// <summary>
    /// Signs an assertion with an elliptic curve, whose signatures .NET's <see cref="SignedXml"/> does not make: the digest is
    /// its own, the algorithm and the value are written anew.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="key">The key.</param>
    public static void Sign(XmlElement element, ECDsa key)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(key);
        using (var any = RSA.Create(2048))
        {
            Sign(element, any);
        }

        var document = element.OwnerDocument;
        Find(document, "SignatureMethod", SignedXml.XmlDsigNamespaceUrl).SetAttribute("Algorithm", "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256");
        var part = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        part.LoadXml(Find(document, "SignedInfo", SignedXml.XmlDsigNamespaceUrl).OuterXml);
        var transform = new XmlDsigExcC14NTransform();
        transform.LoadInput(part);
        using var canonical = (Stream)transform.GetOutput(typeof(Stream));
        Find(document, "SignatureValue", SignedXml.XmlDsigNamespaceUrl).InnerText = Convert.ToBase64String(key.SignData(canonical, HashAlgorithmName.SHA256));
    }

    /// <summary>
    /// Writes an answer that is right but not signed: the persistent name of a person and the attribute with their address.
    /// </summary>
    /// <param name="asked">The request.</param>
    /// <param name="subject">The person's identifier.</param>
    /// <param name="email">The address the provider names.</param>
    /// <returns>The answer.</returns>
    public XmlDocument Write(SamlAsked asked, string subject, string email)
    {
        ArgumentNullException.ThrowIfNull(asked);
        var now = _time.GetUtcNow();
        var (issued, from, until) = (Moment(now), Moment(now.AddMinutes(-1)), Moment(now.AddMinutes(5)));
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        document.LoadXml($"""
            <samlp:Response xmlns:samlp="{Protocol}" xmlns:saml="{Assertion}" ID="_r{Guid.NewGuid():N}" Version="2.0" IssueInstant="{issued}" Destination="{asked.AcsUrl}" InResponseTo="{asked.RequestId}"><saml:Issuer>{EntityId}</saml:Issuer>
              <samlp:Status><samlp:StatusCode Value="urn:oasis:names:tc:SAML:2.0:status:Success"/></samlp:Status>
              <saml:Assertion ID="_a{Guid.NewGuid():N}" Version="2.0" IssueInstant="{issued}"><saml:Issuer>{EntityId}</saml:Issuer>
                <saml:Subject>
                  <saml:NameID Format="urn:oasis:names:tc:SAML:2.0:nameid-format:persistent">{SecurityElement.Escape(subject)}</saml:NameID>
                  <saml:SubjectConfirmation Method="urn:oasis:names:tc:SAML:2.0:cm:bearer">
                    <saml:SubjectConfirmationData InResponseTo="{asked.RequestId}" NotOnOrAfter="{until}" Recipient="{asked.AcsUrl}"/>
                  </saml:SubjectConfirmation>
                </saml:Subject>
                <saml:Conditions NotBefore="{from}" NotOnOrAfter="{until}"><saml:AudienceRestriction><saml:Audience>{asked.ServiceId}</saml:Audience></saml:AudienceRestriction></saml:Conditions>
                <saml:AuthnStatement AuthnInstant="{issued}"><saml:AuthnContext><saml:AuthnContextClassRef>urn:oasis:names:tc:SAML:2.0:ac:classes:PasswordProtectedTransport</saml:AuthnContextClassRef></saml:AuthnContext></saml:AuthnStatement>
                <saml:AttributeStatement><saml:Attribute Name="{EmailAttribute}"><saml:AttributeValue>{SecurityElement.Escape(email)}</saml:AttributeValue></saml:Attribute></saml:AttributeStatement>
              </saml:Assertion>
            </samlp:Response>
            """);
        return document;
    }

    /// <summary>
    /// Signs an element with the provider's own key.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="method">The algorithm of the signature.</param>
    /// <param name="digest">The algorithm of the digest.</param>
    public void Sign(XmlElement element, string method = RsaSha256, string digest = Sha256) => Sign(element, _key, method, digest);

    /// <summary>
    /// Plays a person who signs in: answers the request with a signed assertion.
    /// </summary>
    /// <param name="address">The address the cabinet sent the browser to.</param>
    /// <param name="subject">The person's identifier.</param>
    /// <param name="email">The address the provider names.</param>
    /// <returns>The fields of the form the provider's page posts.</returns>
    public Dictionary<string, string> Approve(string address, string subject, string email)
    {
        var asked = Read(address);
        var answer = Write(asked, subject, email);
        Sign(AssertionOf(answer));
        return new Dictionary<string, string>(StringComparer.Ordinal) { ["SAMLResponse"] = Encode(answer.OuterXml), ["RelayState"] = asked.RelayState };
    }

    /// <summary>
    /// Writes the provider's metadata.
    /// </summary>
    /// <returns>The XML.</returns>
    public string WriteMetadata() => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <md:EntityDescriptor xmlns:md="urn:oasis:names:tc:SAML:2.0:metadata" xmlns:ds="{SignedXml.XmlDsigNamespaceUrl}" entityID="{EntityId}">
          <md:IDPSSODescriptor protocolSupportEnumeration="{Protocol}" WantAuthnRequestsSigned="false">
            <md:KeyDescriptor use="signing"><ds:KeyInfo><ds:X509Data><ds:X509Certificate>{Certificate}</ds:X509Certificate></ds:X509Data></ds:KeyInfo></md:KeyDescriptor>
            <md:SingleSignOnService Binding="urn:oasis:names:tc:SAML:2.0:bindings:HTTP-POST" Location="{SsoUrl}/post"/>
            <md:SingleSignOnService Binding="urn:oasis:names:tc:SAML:2.0:bindings:HTTP-Redirect" Location="{SsoUrl}"/>
          </md:IDPSSODescriptor>
        </md:EntityDescriptor>
        """;

    /// <inheritdoc />
    public void Dispose() => _key.Dispose();

    /// <summary>
    /// Writes a moment as SAML has it.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text.</returns>
    private static string Moment(DateTimeOffset moment) => moment.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
