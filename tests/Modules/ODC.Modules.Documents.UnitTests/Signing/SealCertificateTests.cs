using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The certificate of an organization's electronic seal: where its code is read from, and that neither a personal key
/// answers for a seal nor a seal for a personal signature. The certificates are made here after the attributes the
/// providers' own certificates of the trust list carry; no real seal of an organization has been tried.
/// </summary>
public sealed class SealCertificateTests : IDisposable
{
    /// <summary>
    /// The code of the organization of the document.
    /// </summary>
    private const string Code = "00032112";

    /// <summary>
    /// The code of another organization.
    /// </summary>
    private const string OtherCode = "14360570";

    /// <summary>
    /// The type of a certificate of a signature (ETSI EN 319 412-5).
    /// </summary>
    private const string SignatureType = "0.4.0.1862.1.6.1";

    /// <summary>
    /// The type of a certificate of a seal.
    /// </summary>
    private const string SealType = "0.4.0.1862.1.6.2";

    /// <summary>
    /// The type of a certificate of a web site.
    /// </summary>
    private const string SiteType = "0.4.0.1862.1.6.3";

    /// <summary>
    /// The document.
    /// </summary>
    private static readonly byte[] Data = [1, 2, 3];

    /// <summary>
    /// The authority.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <inheritdoc />
    public void Dispose() => _authority.Dispose();

    [Fact]
    public void A_seal_of_the_organization_is_accepted_and_names_it()
    {
        using var seal = Certificate(SealType, Organization($"NTRUA-{Code}"));

        var verified = Verify(seal, sealOf: Code).Ok();

        Assert.Equal(new SealOwner(Code, "Ліцей № 1"), verified.Seal);
    }

    [Fact]
    public void A_personal_key_never_answers_for_a_seal()
    {
        using var personal = Certificate(SignatureType, TestAuthority.Person("Шевченко", "Тарас Григорович"));
        using var employee = Certificate(SignatureType, Organization($"NTRUA-{Code}"));

        Assert.Equal("certificate_usage", Verify(personal, sealOf: Code).Error?.Code);

        // Not even one that names the very organization.
        Assert.Equal("certificate_usage", Verify(employee, sealOf: Code).Error?.Code);
    }

    [Fact]
    public void A_seal_never_answers_for_a_personal_signature()
    {
        // Even when it carries the signer's own number.
        using var seal = Certificate(SealType, Organization($"NTRUA-{Code}", "1234567899"));

        Assert.Equal("certificate_usage", Verify(seal, sealOf: null).Error?.Code);
    }

    [Fact]
    public void A_certificate_of_a_web_site_is_no_seal()
    {
        using var site = Certificate(SiteType, Organization($"NTRUA-{Code}"));

        Assert.Equal("certificate_usage", Verify(site, sealOf: Code).Error?.Code);
    }

    [Theory]
    [InlineData("NTRUA-14360570")]
    [InlineData("VATUA-00032112")]
    [InlineData("NTRPL-00032112")]
    [InlineData("NTRUA-0003211")]
    [InlineData(null)]
    public void A_seal_of_another_organization_or_without_its_code_is_refused(string? identifier)
    {
        using var seal = Certificate(SealType, Organization(identifier));

        var refused = Verify(seal, sealOf: Code);

        Assert.Equal((ErrorType.Conflict, DocumentSignatureVerifier.OtherOrganizationCode), (refused.Failure(), refused.Error?.Code));
    }

    [Fact]
    public void The_code_is_read_from_the_national_attribute_too_and_two_different_ones_name_nobody()
    {
        using var national = Certificate(SealType, Organization(null), Attribute(Code));
        using var both = Certificate(SealType, Organization($"NTRUA-{Code}"), Attribute(Code));
        using var different = Certificate(SealType, Organization($"NTRUA-{Code}"), Attribute(OtherCode));

        Assert.Equal(Code, DocumentSignatureVerifier.OrganizationCodeOf(national));
        Assert.Equal(Code, DocumentSignatureVerifier.OrganizationCodeOf(both));
        Assert.Null(DocumentSignatureVerifier.OrganizationCodeOf(different));
        Assert.Equal(DocumentSignatureVerifier.OtherOrganizationCode, Verify(different, sealOf: Code).Error?.Code);
    }

    [Fact]
    public void The_national_usage_makes_a_seal_only_where_no_type_says_otherwise()
    {
        var usage = new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.2.804.2.1.1.1.3.9") }, critical: false);
        using var national = Certificate(null, Organization($"NTRUA-{Code}"), usage);
        using var contradicting = Certificate(SignatureType, Organization($"NTRUA-{Code}"), usage);

        Assert.True(QualifiedStatements.IsSeal(national));
        Assert.False(QualifiedStatements.IsSeal(contradicting));
        Assert.True(QualifiedStatements.IsForAnother(contradicting));
    }

    /// <summary>
    /// The name of an organization as the providers write it.
    /// </summary>
    /// <param name="identifier">The organization identifier (ETSI EN 319 412-1), or <see langword="null"/> for none.</param>
    /// <param name="taxNumber">A person's taxpayer number, or <see langword="null"/> for none.</param>
    /// <returns>The name.</returns>
    private static X500DistinguishedName Organization(string? identifier, string? taxNumber = null)
    {
        var name = new X500DistinguishedNameBuilder();
        name.AddOrganizationName("Ліцей № 1");
        name.AddCommonName("Ліцей № 1");
        if (identifier is not null)
        {
            name.Add("2.5.4.97", identifier, UniversalTagNumber.UTF8String);
        }

        if (taxNumber is not null)
        {
            name.Add("2.5.4.5", $"TINUA-{taxNumber}", UniversalTagNumber.PrintableString);
        }

        return name.Build();
    }

    /// <summary>
    /// The national attribute with the code of an organization, in the extension of the subject's attributes.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The extension.</returns>
    private static X509Extension Attribute(string code)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("1.2.804.2.1.1.1.11.1.4.2.1");
                using (writer.PushSetOf())
                {
                    writer.WriteCharacterString(UniversalTagNumber.PrintableString, code);
                }
            }
        }

        return new X509Extension("2.5.29.9", writer.Encode(), false);
    }

    /// <summary>
    /// The statements of a qualified certificate.
    /// </summary>
    /// <param name="type">What the certificate is for, or <see langword="null"/> when it does not say.</param>
    /// <returns>The extension.</returns>
    private static X509Extension Statements(string? type)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("0.4.0.1862.1.1");
            }

            if (type is not null)
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier("0.4.0.1862.1.6");
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier(type);
                    }
                }
            }
        }

        return new X509Extension(QualifiedStatements.Oid, writer.Encode(), false);
    }

    /// <summary>
    /// Issues a qualified certificate.
    /// </summary>
    /// <param name="type">What it is for, or <see langword="null"/> when it does not say.</param>
    /// <param name="subject">The owner.</param>
    /// <param name="extensions">Further extensions.</param>
    /// <returns>The certificate with its key.</returns>
    private X509Certificate2 Certificate(string? type, X500DistinguishedName subject, params X509Extension[] extensions)
        => _authority.Issue(subject, DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow.AddYears(1), qualified: false, extensions: [Statements(type), .. extensions]);

    /// <summary>
    /// Signs the document with a certificate and has the server verify it.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="sealOf">The code of the organization whose seal is asked for, or <see langword="null"/> for a person's signature.</param>
    /// <returns>What the verifier says.</returns>
    private Result<VerifiedSignature> Verify(X509Certificate2 certificate, string? sealOf)
    {
        using var pdf = new PdfInspection(PdfLimits.Default);
        using var xml = new XadesInspection(XadesLimits.Default);
        var verifier = new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), pdf, xml);
        var cms = new SignedCms(new ContentInfo(Data), detached: true);
        cms.ComputeSignature(SignatureChecks.Signer(certificate, DateTimeOffset.UtcNow));
        var now = DateTimeOffset.UtcNow;
        return verifier.Verify(new SignatureEvidence(SignatureFormat.CAdES, Data, cms.Encode(), null, now.AddDays(-1), now.AddMinutes(10), now, "1234567899") { SealOf = sealOf });
    }
}
