using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Saml.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// What an answer of a SAML 2.0 provider must be before it proves a person, every known way to forge one, and the rules of the
/// provider's settings and metadata.
/// </summary>
public sealed class SamlAssertionTests : IDisposable
{
    /// <summary>
    /// The person's address.
    /// </summary>
    private const string Email = "person@company.example";

    /// <summary>
    /// The identifier of the request of this browser.
    /// </summary>
    private const string RequestId = "_request-of-this-browser";

    /// <summary>
    /// What the cabinet is called.
    /// </summary>
    private static readonly SamlServiceDto Service = SamlAddresses.Of("https://cabinet.example/");

    /// <summary>
    /// What the browser brought to the provider.
    /// </summary>
    private static readonly SamlAsked Asked = new(RequestId, Service.AcsUrl, Service.EntityId, "state", null);

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The provider.
    /// </summary>
    private readonly FakeSamlProvider _server;

    /// <summary>
    /// The checked rules.
    /// </summary>
    private readonly SamlAssertions _assertions;

    /// <summary>
    /// Initializes a new instance of the <see cref="SamlAssertionTests"/> class.
    /// </summary>
    public SamlAssertionTests()
    {
        _server = new FakeSamlProvider(_clock);
        _assertions = new SamlAssertions(_clock);
    }

    /// <summary>
    /// Gets the changes of a right answer that make it wrong although it is signed: the element, its attribute (none for the
    /// text), the value (none to take it away) and the problem.
    /// </summary>
    public static TheoryData<string, string?, string?, string> WrongValues => new()
    {
        { "Response", "InResponseTo", "_another", "in-response-to" },
        { "Response", "InResponseTo", null, "in-response-to" },
        { "Response", "Destination", "https://other.example/acs", "destination" },
        { "Response", "Version", "1.1", "form" },
        { "StatusCode", "Value", "urn:oasis:names:tc:SAML:2.0:status:Responder", "status" },
        { "Assertion", "Version", "1.1", "form" },
        { "Assertion", "IssueInstant", null, "issue-instant" },
        { "Assertion", "IssueInstant", "2026-12-25T09:05:00Z", "issue-instant" },
        { "Assertion/Issuer", null, "https://other.example/metadata", "issuer" },
        { "Assertion/Issuer", null, "https://saml.idp.example/metadata/", "issuer" },
        { "Audience", null, "https://other.example/metadata", "audience" },
        { "Conditions", "NotOnOrAfter", "2026-12-25T08:58:59Z", "time" },
        { "Conditions", "NotBefore", "2026-12-25T09:01:01Z", "time" },
        { "Conditions", "NotOnOrAfter", "tomorrow", "time" },
        { "SubjectConfirmation", "Method", "urn:oasis:names:tc:SAML:2.0:cm:sender-vouches", "confirmation" },
        { "SubjectConfirmationData", "Recipient", "https://other.example/acs", "confirmation" },
        { "SubjectConfirmationData", "Recipient", null, "confirmation" },
        { "SubjectConfirmationData", "InResponseTo", "_another", "confirmation" },
        { "SubjectConfirmationData", "InResponseTo", null, "confirmation" },
        { "SubjectConfirmationData", "NotOnOrAfter", "2026-12-25T08:58:59Z", "confirmation" },
        { "SubjectConfirmationData", "NotOnOrAfter", null, "confirmation" },
        { "AuthnStatement", "SessionNotOnOrAfter", "2026-12-25T08:00:00Z", "authentication" },
        { "NameID", "Format", "urn:oasis:names:tc:SAML:2.0:nameid-format:transient", "subject" },
        { "NameID", "Format", null, "subject" },
        { "NameID", "SPNameQualifier", "https://other.example/metadata", "subject" },
        { "NameID", null, " ", "subject" },
        { "Attribute", "Name", "mail", "email" },
        { "AttributeValue", null, "not an address", "email" },
        { "AttributeValue", null, "person@other.example", "domain" },
        { "AttributeValue", null, "person@sub.company.example", "domain" },
    };

    /// <summary>
    /// Gets the parts an assertion never goes without, with the problem.
    /// </summary>
    public static TheoryData<string, string> MissingParts => new()
    {
        { "Conditions", "conditions" },
        { "AudienceRestriction", "audience" },
        { "SubjectConfirmation", "confirmation" },
        { "AuthnStatement", "authentication" },
        { "AttributeStatement", "email" },
    };

    /// <summary>
    /// Gets the ways to put a forged assertion beside or around the signed one (the known kinds of signature wrapping).
    /// </summary>
    public static TheoryData<string> Wrappings => ["before", "after", "inside-forged", "in-signature", "in-extensions", "response-around", "response-in-signature", "same-id"];

    /// <inheritdoc />
    public void Dispose() => _server.Dispose();

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void A_right_answer_proves_the_person_whichever_of_the_two_is_signed(bool assertion, bool response)
    {
        var answer = _server.Write(Asked, "subject-1", "Person@Company.Example");
        if (assertion)
        {
            _server.Sign(FakeSamlProvider.AssertionOf(answer));
        }

        if (response)
        {
            _server.Sign(answer.DocumentElement!);
        }

        var check = Check(answer);

        Assert.Null(check.Problem);
        Assert.Equal(new SsoIdentity("subject-1", Email), check.Identity);
        Assert.Equal(FakeSamlProvider.AssertionOf(answer).GetAttribute("ID"), check.AssertionId);
    }

    [Theory]
    [MemberData(nameof(WrongValues))]
    public void A_signed_answer_with_a_wrong_value_proves_nobody(string place, string? attribute, string? value, string problem)
    {
        var answer = _server.Write(Asked, "subject-1", Email);
        var element = place switch
        {
            "Response" => answer.DocumentElement!,
            "StatusCode" => FakeSamlProvider.Find(answer, place, FakeSamlProvider.Protocol),
            "Assertion/Issuer" => Assert.IsType<XmlElement>(FakeSamlProvider.AssertionOf(answer).FirstChild),
            _ => FakeSamlProvider.Find(answer, place),
        };
        if (attribute is null)
        {
            element.InnerText = value!;
        }
        else if (value is null)
        {
            element.RemoveAttribute(attribute);
        }
        else
        {
            element.SetAttribute(attribute, value);
        }

        _server.Sign(FakeSamlProvider.AssertionOf(answer));

        Refused(answer, problem);
    }

    [Theory]
    [MemberData(nameof(MissingParts))]
    public void An_assertion_without_a_part_proves_nobody(string part, string problem)
    {
        var answer = _server.Write(Asked, "subject-1", Email);
        var element = FakeSamlProvider.Find(answer, part);
        element.ParentNode!.RemoveChild(element);
        _server.Sign(FakeSamlProvider.AssertionOf(answer));

        Refused(answer, problem);
    }

    [Fact]
    public void An_unsigned_answer_and_a_changed_one_prove_nobody()
    {
        Refused(_server.Write(Asked, "subject-1", Email), "unsigned");

        var changed = Signed();
        FakeSamlProvider.Find(changed, "AttributeValue").InnerText = "director@company.example";
        Refused(changed, "signature-digest");

        // The signature of the assertion does not stand for a wrong one of the answer.
        var half = Signed();
        _server.Sign(half.DocumentElement!);
        half.DocumentElement!.SetAttribute("Consent", "changed");
        Refused(half, "signature-digest");
    }

    [Fact]
    public void Only_a_pinned_certificate_in_force_counts_whatever_the_signature_says_of_its_key()
    {
        using var another = RSA.Create(2048);
        var forged = _server.Write(Asked, "subject-1", Email);
        FakeSamlProvider.Sign(FakeSamlProvider.AssertionOf(forged), another);
        var info = forged.CreateElement("KeyInfo", SignedXml.XmlDsigNamespaceUrl);
        info.InnerText = _server.Certificate;
        FakeSamlProvider.Find(forged, "Signature", SignedXml.XmlDsigNamespaceUrl).AppendChild(info);
        Refused(forged, "signature");

        // Two certificates stand side by side while the provider changes its key.
        var request = new CertificateRequest("CN=Next", another, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Assert.NotNull(Check(forged, Provider(_server.Certificate, FakeSamlProvider.CertificateOf(request, _clock))).Identity);

        _clock.Advance(TimeSpan.FromDays(366));
        Refused(Signed(), "signature");
    }

    [Fact]
    public void An_elliptic_key_signs_too()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var answer = _server.Write(Asked, "subject-1", Email);
        FakeSamlProvider.Sign(FakeSamlProvider.AssertionOf(answer), key);
        var certificate = FakeSamlProvider.CertificateOf(new CertificateRequest("CN=EC", key, HashAlgorithmName.SHA256), _clock);

        Assert.NotNull(Check(answer, Provider(certificate)).Identity);

        // A key of one kind never checks a signature that says it is of the other.
        Refused(answer, "signature");
    }

    [Theory]
    [InlineData("http://www.w3.org/2000/09/xmldsig#rsa-sha1", "http://www.w3.org/2001/04/xmlenc#sha256")]
    [InlineData("http://www.w3.org/2001/04/xmldsig-more#rsa-sha256", "http://www.w3.org/2000/09/xmldsig#sha1")]
    public void Sha1_is_refused_in_the_signature_and_in_the_digest(string method, string digest)
    {
        var answer = _server.Write(Asked, "subject-1", Email);
        _server.Sign(FakeSamlProvider.AssertionOf(answer), method, digest);

        Refused(answer, "signature-algorithm");
    }

    [Theory]
    [MemberData(nameof(Wrappings))]
    public void A_forged_assertion_beside_or_around_the_signed_one_proves_nobody(string kind)
    {
        var answer = Signed();
        var root = answer.DocumentElement!;
        var genuine = FakeSamlProvider.AssertionOf(answer);
        var signature = FakeSamlProvider.Find(answer, "Signature", SignedXml.XmlDsigNamespaceUrl);
        var forged = (XmlElement)genuine.CloneNode(deep: true);
        forged.SetAttribute("ID", kind == "same-id" ? genuine.GetAttribute("ID") : "_forged");
        forged.RemoveChild(forged.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!);
        ((XmlElement)forged.GetElementsByTagName("AttributeValue", FakeSamlProvider.Assertion)[0]!).InnerText = "director@company.example";
        switch (kind)
        {
            case "before" or "same-id":
                root.InsertBefore(forged, genuine);
                break;
            case "after":
                root.AppendChild(forged);
                break;
            case "inside-forged":
                root.ReplaceChild(forged, genuine);
                forged.AppendChild(genuine);
                break;
            case "in-signature":
                // The forged one carries the genuine signature, which holds the element it names.
                root.ReplaceChild(forged, genuine);
                genuine.RemoveChild(signature);
                forged.InsertAfter(signature, forged.FirstChild);
                signature.AppendChild(answer.CreateElement("Object", SignedXml.XmlDsigNamespaceUrl))!.AppendChild(genuine);
                break;
            case "in-extensions":
                root.ReplaceChild(forged, genuine);
                root.InsertAfter(answer.CreateElement("samlp", "Extensions", FakeSamlProvider.Protocol), root.FirstChild)!.AppendChild(genuine);
                break;
            default:
                answer = WrapResponse(kind == "response-in-signature");
                break;
        }

        var check = Check(answer);
        string?[] problems = ["assertions", "identifiers", "signature-place"];

        Assert.Null(check.Identity);
        Assert.Contains(check.Problem, problems);
    }

    [Theory]
    [InlineData("URI", "")]
    [InlineData("URI", "#_another")]
    [InlineData("URI", "#xpointer(/)")]
    public void A_signature_of_anything_but_its_own_element_is_refused(string attribute, string value)
    {
        var answer = Signed();
        FakeSamlProvider.Find(answer, "Reference", SignedXml.XmlDsigNamespaceUrl).SetAttribute(attribute, value);

        Refused(answer, "signature-reference");
    }

    [Fact]
    public void Other_transforms_and_a_second_reference_are_refused()
    {
        var transformed = Signed();
        FakeSamlProvider.Find(transformed, "Transform", SignedXml.XmlDsigNamespaceUrl).SetAttribute("Algorithm", "http://www.w3.org/TR/1999/REC-xslt-19991116");
        Refused(transformed, "signature-transform");

        var inclusive = Signed();
        FakeSamlProvider.Find(inclusive, "CanonicalizationMethod", SignedXml.XmlDsigNamespaceUrl).SetAttribute("Algorithm", SignedXml.XmlDsigC14NTransformUrl);
        Refused(inclusive, "signature-transform");

        var doubled = Signed();
        var reference = FakeSamlProvider.Find(doubled, "Reference", SignedXml.XmlDsigNamespaceUrl);
        reference.ParentNode!.AppendChild(reference.CloneNode(deep: true));
        Refused(doubled, "signature-form");
    }

    [Fact]
    public void A_comment_cuts_no_value_short()
    {
        // The signature does not see comments, so anybody may put one in; a reader that stops at it takes a part for the whole.
        var xml = Signed("director@company.example.evil.example").OuterXml.Replace("company.example.evil", "company.example<!-- -->.evil", StringComparison.Ordinal);
        Assert.Equal("domain", Check(xml).Problem);

        var subject = _server.Write(Asked, "subject-10", Email);
        _server.Sign(FakeSamlProvider.AssertionOf(subject));
        Assert.Equal("subject-10", Check(subject.OuterXml.Replace("subject-10", "subject-1<!-- -->0", StringComparison.Ordinal)).Identity?.Subject);
    }

    [Fact]
    public void Xml_beyond_the_rules_is_not_read()
    {
        var right = Signed().OuterXml;

        Assert.Equal("form", Check("<!DOCTYPE r [<!ENTITY e \"x\">]>" + right).Problem);
        Assert.Equal("form", Check("<!DOCTYPE r SYSTEM \"https://evil.example/r.dtd\">" + right).Problem);
        Assert.Equal("form", Check("<?xml-stylesheet href=\"https://evil.example\"?>" + right).Problem);
        Assert.Equal("form", Check(right + new string(' ', SamlXml.MaxLength)).Problem);
        Assert.Equal("form", Check(string.Concat(Enumerable.Repeat("<a>", 100)) + string.Concat(Enumerable.Repeat("</a>", 100))).Problem);
        Assert.Equal("form", Check("<a>" + string.Concat(Enumerable.Repeat("<b/>", 20_000)) + "</a>").Problem);
        Assert.Equal("form", Check("not xml").Problem);
        Assert.Equal("form", _assertions.Check("not base64!", Provider(_server.Certificate), RequestId, Service).Problem);
        Assert.Equal("form", _assertions.Check(Convert.ToBase64String([0x3C, 0xFF, 0xFE]), Provider(_server.Certificate), RequestId, Service).Problem);
        Assert.Equal("form", _assertions.Check(null, Provider(_server.Certificate), RequestId, Service).Problem);
    }

    [Fact]
    public void An_encrypted_assertion_and_an_unknown_condition_are_refused()
    {
        var encrypted = _server.Write(Asked, "subject-1", Email);
        encrypted.DocumentElement!.ReplaceChild(encrypted.CreateElement("saml", "EncryptedAssertion", FakeSamlProvider.Assertion), FakeSamlProvider.AssertionOf(encrypted));
        _server.Sign(encrypted.DocumentElement);
        Refused(encrypted, "encrypted");

        var unknown = _server.Write(Asked, "subject-1", Email);
        FakeSamlProvider.Find(unknown, "Conditions").AppendChild(unknown.CreateElement("saml", "Condition", FakeSamlProvider.Assertion));
        _server.Sign(FakeSamlProvider.AssertionOf(unknown));
        Refused(unknown, "conditions");
    }

    [Fact]
    public void A_signed_answer_names_its_destination()
    {
        var answer = _server.Write(Asked, "subject-1", Email);
        answer.DocumentElement!.RemoveAttribute("Destination");
        _server.Sign(FakeSamlProvider.AssertionOf(answer));
        Assert.NotNull(Check(answer).Identity);

        _server.Sign(answer.DocumentElement);
        Refused(answer, "destination");
    }

    [Fact]
    public void Two_values_of_an_attribute_name_nobody()
    {
        var answer = _server.Write(Asked, "subject-1", Email);
        var value = FakeSamlProvider.Find(answer, "AttributeValue");
        value.ParentNode!.AppendChild(value.CloneNode(deep: true));
        _server.Sign(FakeSamlProvider.AssertionOf(answer));

        Refused(answer, "email");
    }

    [Fact]
    public void The_identifier_may_come_from_an_attribute_and_the_address_from_the_name()
    {
        var settings = new SamlSettings(FakeSamlProvider.SsoUrl, [_server.Certificate], FakeSamlProvider.EmailAttribute, null);
        var provider = new IdentityProvider("Компанія", FakeSamlProvider.EntityId, null, ["company.example"], isEnabled: true, saml: settings);
        var answer = _server.Write(Asked, Email, "employee-7");
        FakeSamlProvider.Find(answer, "NameID").SetAttribute("Format", "urn:oasis:names:tc:SAML:1.1:nameid-format:emailAddress");
        _server.Sign(FakeSamlProvider.AssertionOf(answer));

        Assert.Equal(new SsoIdentity("employee-7", Email), Check(answer, provider).Identity);
    }

    [Fact]
    public void The_settings_of_a_provider_keep_to_the_rules()
    {
        using var weak = RSA.Create(1024);
        var weakCertificate = FakeSamlProvider.CertificateOf(new CertificateRequest("CN=Weak", weak, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), _clock);
        var pem = $"-----BEGIN CERTIFICATE-----\n{_server.Certificate}\n-----END CERTIFICATE-----\n";
        var right = new SamlSettings(FakeSamlProvider.SsoUrl, [pem, _server.Certificate], " ", FakeSamlProvider.EmailAttribute);

        // The same certificate twice is one, and an empty attribute is none.
        var provider = Create(right);
        Assert.Equal([_server.Certificate], provider.ListSamlCertificates());
        Assert.Null(provider.SamlSubjectAttribute);
        Assert.Equal(string.Empty, provider.ClientIdentifier);

        Assert.Throws<DomainException>(() => Create(right with { Certificates = [] }));
        Assert.Throws<DomainException>(() => Create(right with { Certificates = [weakCertificate] }));
        Assert.Throws<DomainException>(() => Create(right with { Certificates = [weak.ExportRSAPrivateKeyPem()] }));
        Assert.Throws<DomainException>(() => Create(right with { Certificates = [pem + weak.ExportRSAPrivateKeyPem()] }));
        Assert.Throws<DomainException>(() => Create(right with { SsoUrl = "http://saml.idp.example/sso" }));
        Assert.Throws<DomainException>(() => Create(right with { SsoUrl = "javascript:alert(1)" }));
        Assert.Throws<DomainException>(() => Create(right with { EmailAttribute = null }));
        Assert.Throws<DomainException>(() => provider.Set("Компанія", FakeIdentityProvider.Issuer, "id", ["company.example"], isEnabled: true));
    }

    [Fact]
    public void Metadata_fill_the_settings()
    {
        var read = SamlMetadata.Read(_server.WriteMetadata(), _clock.GetUtcNow()).Value!;

        Assert.Equal((FakeSamlProvider.EntityId, FakeSamlProvider.SsoUrl, false), (read.EntityId, read.SsoUrl, read.WantsSignedRequests));
        Assert.Equal(_server.Certificate, Assert.Single(read.Certificates).Content);

        // The cabinet's own metadata, a document that is over and one with a document type are no provider's.
        string[] others =
        [
            SamlMetadata.Write(Service),
            _server.WriteMetadata().Replace("entityID=", "validUntil=\"2026-12-24T00:00:00Z\" entityID=", StringComparison.Ordinal),
            "<!DOCTYPE r><r/>",
            "текст",
        ];
        Assert.All(others, text => Assert.Equal(SamlMetadata.UnreadableCode, SamlMetadata.Read(text, _clock.GetUtcNow()).Error?.Code));
    }

    [Fact]
    public void A_provider_is_told_of_a_month_before_its_last_certificate_ends()
    {
        // Review R17-06: a certificate that ended is refused, and that day the sign-in through the provider stopped for
        // everybody with no warning before it.
        var start = _clock.GetUtcNow();
        var provider = Provider(_server.Certificate);
        var ends = start.AddYears(1);
        Assert.Null(SamlCertificateWatch.EndOf(provider, start));
        Assert.Null(SamlCertificateWatch.EndOf(provider, ends - SamlCertificateWatch.Ahead));

        var soon = SamlCertificateWatch.EndOf(provider, ends - SamlCertificateWatch.Ahead + TimeSpan.FromMinutes(1));
        Assert.Equal(new SamlCertificateEnd("Компанія", ends), soon);
        Assert.Equal(ends, SamlCertificateWatch.EndOf(provider, ends.AddDays(3))?.EndsAt);

        // The provider's next certificate pinned beside the former one: the sign-in goes on, so nothing is told.
        _clock.Advance(TimeSpan.FromDays(350));
        using var key = RSA.Create(2048);
        var next = FakeSamlProvider.CertificateOf(new CertificateRequest("CN=Next", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), _clock);
        var renewed = Provider(_server.Certificate, next);
        Assert.Null(SamlCertificateWatch.EndOf(renewed, _clock.GetUtcNow()));
        Assert.Equal(_clock.GetUtcNow().AddYears(1), SamlCertificateWatch.EndOf(renewed, _clock.GetUtcNow().AddDays(340))?.EndsAt);
    }

    /// <summary>
    /// Creates a provider of SAML.
    /// </summary>
    /// <param name="settings">Its settings.</param>
    /// <returns>The provider.</returns>
    private static IdentityProvider Create(SamlSettings settings)
        => new("Компанія", FakeSamlProvider.EntityId, null, ["company.example"], isEnabled: true, saml: settings);

    /// <summary>
    /// A provider with these certificates.
    /// </summary>
    /// <param name="certificates">The certificates.</param>
    /// <returns>The provider.</returns>
    private static IdentityProvider Provider(params string[] certificates)
        => Create(new SamlSettings(FakeSamlProvider.SsoUrl, certificates, null, FakeSamlProvider.EmailAttribute));

    /// <summary>
    /// Writes a right answer with a signed assertion.
    /// </summary>
    /// <param name="email">The address it names.</param>
    /// <returns>The answer.</returns>
    private XmlDocument Signed(string email = Email)
    {
        var answer = _server.Write(Asked, "subject-1", email);
        _server.Sign(FakeSamlProvider.AssertionOf(answer));
        return answer;
    }

    /// <summary>
    /// Puts a signed answer inside a forged one.
    /// </summary>
    /// <param name="inSignature">Whether the genuine answer stands in the signature the forged one carries.</param>
    /// <returns>The forged answer.</returns>
    private XmlDocument WrapResponse(bool inSignature)
    {
        var genuine = _server.Write(Asked, "subject-1", Email);
        _server.Sign(genuine.DocumentElement!);
        var forged = _server.Write(Asked, "subject-2", "director@company.example");
        var signature = (XmlElement)forged.ImportNode(FakeSamlProvider.Find(genuine, "Signature", SignedXml.XmlDsigNamespaceUrl), deep: true);
        var inner = forged.ImportNode(genuine.DocumentElement!, deep: true);
        forged.DocumentElement!.InsertAfter(signature, forged.DocumentElement.FirstChild);
        if (inSignature)
        {
            signature.AppendChild(forged.CreateElement("Object", SignedXml.XmlDsigNamespaceUrl))!.AppendChild(inner);
        }
        else
        {
            forged.DocumentElement.AppendChild(inner);
        }

        return forged;
    }

    /// <summary>
    /// Checks an answer.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="provider">The provider, else the one that pins the certificate of the server.</param>
    /// <returns>The outcome.</returns>
    private SamlCheck Check(XmlDocument answer, IdentityProvider? provider = null) => Check(answer.OuterXml, provider);

    /// <summary>
    /// Checks an answer.
    /// </summary>
    /// <param name="xml">The answer.</param>
    /// <param name="provider">The provider, else the one that pins the certificate of the server.</param>
    /// <returns>The outcome.</returns>
    private SamlCheck Check(string xml, IdentityProvider? provider = null)
        => _assertions.Check(FakeSamlProvider.Encode(xml), provider ?? Provider(_server.Certificate), RequestId, Service);

    /// <summary>
    /// Checks that an answer is refused.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="problem">Why.</param>
    private void Refused(XmlDocument answer, string problem)
    {
        var check = Check(answer);
        Assert.Null(check.Identity);
        Assert.Equal(problem, check.Problem);
    }
}
