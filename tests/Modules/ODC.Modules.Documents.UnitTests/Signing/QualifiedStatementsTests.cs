using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// What a certificate states about itself (audit SIG-03): qualified by the statement of ETSI EN 319 412-5 or the national
/// one, and of a signature, not a seal or a web site.
/// </summary>
public sealed class QualifiedStatementsTests : IDisposable
{
    /// <summary>
    /// The ETSI statement of a qualified certificate.
    /// </summary>
    private const string Compliance = "0.4.0.1862.1.1";

    /// <summary>
    /// The national statement of a qualified certificate.
    /// </summary>
    private const string National = "1.2.804.2.1.1.1.2.1";

    /// <summary>
    /// The statement of what the certificate is for.
    /// </summary>
    private const string Type = "0.4.0.1862.1.6";

    /// <summary>
    /// The authority.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <inheritdoc />
    public void Dispose() => _authority.Dispose();

    [Fact]
    public void The_statement_of_etsi_or_the_national_one_makes_a_certificate_qualified()
    {
        Assert.True(IsQualified(Statements((Compliance, []))));
        Assert.True(IsQualified(Statements((National, []))));

        // An empty extension, one with other statements only, one that is no list or states a thing twice.
        Assert.False(IsQualified(Statements()));
        Assert.False(IsQualified(Statements(("0.4.0.1862.1.4", []))));
        Assert.False(IsQualified([1, 2, 3]));
        Assert.False(IsQualified(Statements((Compliance, []), (Compliance, []))));
        using var none = Certificate(null);
        Assert.False(QualifiedStatements.IsQualified(none));
    }

    [Theory]
    [InlineData("0.4.0.1862.1.6.1", false)]
    [InlineData("0.4.0.1862.1.6.2", true)]
    [InlineData("0.4.0.1862.1.6.3", true)]
    public void A_certificate_of_a_seal_or_a_web_site_is_no_certificate_of_a_signature(string type, bool forAnother)
    {
        using var certificate = Certificate(Statements((Compliance, []), (Type, [type])));

        Assert.True(QualifiedStatements.IsQualified(certificate));
        Assert.Equal(forAnother, QualifiedStatements.IsForAnother(certificate));
    }

    [Fact]
    public void The_national_usage_of_a_seal_is_no_signature()
    {
        using var seal = _authority.Issue(
            TestAuthority.Person("Шевченко", "Тарас Григорович"),
            DateTimeOffset.UtcNow.AddYears(-1),
            DateTimeOffset.UtcNow.AddYears(1),
            extensions: [new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.2.804.2.1.1.1.3.9") }, critical: false)]);

        Assert.True(QualifiedStatements.IsForAnother(seal));
    }

    [Fact]
    public void A_signature_of_a_seal_or_with_an_empty_statement_is_refused()
    {
        using var pdf = new PdfInspection(PdfLimits.Default);
        using var xml = new XadesInspection(XadesLimits.Default);
        var verifier = new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), pdf, xml);
        string? Refusal(byte[] statements)
        {
            using var certificate = Certificate(statements);
            var cms = new SignedCms(new ContentInfo([1, 2, 3]), detached: true);
            cms.ComputeSignature(SignatureChecks.Signer(certificate, DateTimeOffset.UtcNow));
            var now = DateTimeOffset.UtcNow;
            return verifier.Verify(new SignatureEvidence(SignatureFormat.CAdES, new byte[] { 1, 2, 3 }, cms.Encode(), null, now.AddDays(-1), now.AddMinutes(10), now, "1234567899")).Error?.Code;
        }

        Assert.Null(Refusal(Statements((Compliance, []), (Type, ["0.4.0.1862.1.6.1"]))));
        Assert.Null(Refusal(Statements((National, []))));
        Assert.Equal("certificate_usage", Refusal(Statements((Compliance, []), (Type, ["0.4.0.1862.1.6.2"]))));
        Assert.Equal("certificate_not_qualified", Refusal(Statements()));
    }

    /// <summary>
    /// Writes the extension.
    /// </summary>
    /// <param name="statements">The statements with the identifiers each lists.</param>
    /// <returns>The extension's value (DER).</returns>
    private static byte[] Statements(params (string Oid, string[] Types)[] statements)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            foreach (var (oid, types) in statements)
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(oid);
                    if (types.Length > 0)
                    {
                        using (writer.PushSequence())
                        {
                            foreach (var type in types)
                            {
                                writer.WriteObjectIdentifier(type);
                            }
                        }
                    }
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// Whether a certificate with an extension is qualified.
    /// </summary>
    /// <param name="statements">The extension's value.</param>
    /// <returns>Whether it is.</returns>
    private bool IsQualified(byte[] statements)
    {
        using var certificate = Certificate(statements);
        return QualifiedStatements.IsQualified(certificate);
    }

    /// <summary>
    /// A certificate of a person with an extension of statements.
    /// </summary>
    /// <param name="statements">The extension's value, or <see langword="null"/> for none.</param>
    /// <returns>The certificate.</returns>
    private X509Certificate2 Certificate(byte[]? statements) => _authority.Issue(
        TestAuthority.Person("Шевченко", "Тарас Григорович"),
        DateTimeOffset.UtcNow.AddYears(-1),
        DateTimeOffset.UtcNow.AddYears(1),
        qualified: false,
        extensions: statements is null ? [] : [new X509Extension(QualifiedStatements.Oid, statements, false)]);
}
