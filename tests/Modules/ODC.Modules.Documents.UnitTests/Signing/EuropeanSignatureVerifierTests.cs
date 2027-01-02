using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Validation;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// A signature made with a certificate issued in the EU (ADR 0015): the cabinet's own verifier reads and checks the file, and
/// the trust in the certificate is what the European validation service concluded about that very file — nothing less than
/// <c>TOTAL_PASSED</c> and <c>QESig</c> for the certificate the cabinet itself found in the signature.
/// </summary>
public sealed class EuropeanSignatureVerifierTests : IDisposable
{
    /// <summary>
    /// The identifier the author named.
    /// </summary>
    private const string Identifier = "PNOEE-38001085718";

    /// <summary>
    /// The moment of the checks.
    /// </summary>
    private static readonly DateTimeOffset Now = DocumentWorld.Start;

    /// <summary>
    /// An authority the Ukrainian trust list does not know.
    /// </summary>
    private readonly TestAuthority _authority = new("EU QTSP CA");

    /// <summary>
    /// The signer's certificate.
    /// </summary>
    private readonly X509Certificate2 _signer;

    /// <summary>
    /// The unsigned PDF.
    /// </summary>
    private readonly byte[] _pdf = SignedElsewhere.PlainPdf();

    /// <summary>
    /// The PDF with the signer's signature.
    /// </summary>
    private readonly byte[] _signed;

    /// <summary>
    /// The validation service.
    /// </summary>
    private readonly ScriptedEuropeanValidator _validator = new() { IsConfigured = true };

    /// <summary>
    /// The bounds of reading a PDF.
    /// </summary>
    private readonly PdfInspection _pdfInspection = new(PdfLimits.Default);

    /// <summary>
    /// The bounds of reading XML.
    /// </summary>
    private readonly XadesInspection _xadesInspection = new(XadesLimits.Default);

    /// <summary>
    /// Initializes a new instance of the <see cref="EuropeanSignatureVerifierTests"/> class.
    /// </summary>
    public EuropeanSignatureVerifierTests()
    {
        _signer = _authority.Issue(Person(Identifier), Now.AddYears(-1), Now.AddYears(1));
        _signed = SignedElsewhere.Pdf(_pdf, _signer);
        _validator.Answer = Concluded(_signer, EuropeanFinding.TotalPassed, null, EuropeanFinding.QualifiedSignature);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _signer.Dispose();
        _authority.Dispose();
        _pdfInspection.Dispose();
        _xadesInspection.Dispose();
    }

    [Fact]
    public async Task A_signature_the_tool_concluded_to_be_qualified_is_taken_with_the_tools_words()
    {
        var verified = (await VerifyAsync()).Ok();

        Assert.Equal(SignatureCheck.European, verified.Signature.Check);
        Assert.Equal((EuropeanFinding.TotalPassed, EuropeanFinding.QualifiedSignature), (verified.Finding.Indication, verified.Finding.Qualification));
        Assert.StartsWith("EU DSS: TOTAL_PASSED, QESig; trusted lists of ", verified.Describe(), StringComparison.Ordinal);

        // The service was asked once, about the whole signed file.
        var asked = Assert.Single(_validator.Asked);
        Assert.Equal(_signed, asked.Signed);
        Assert.Empty(asked.Original);
    }

    [Fact]
    public async Task The_cabinet_checks_the_file_itself_before_the_service_is_asked()
    {
        // Another identifier: somebody else's certificate, whatever the tool would say of it.
        Assert.Equal("certificate_other_person", (await VerifyAsync(identifier: "PNOEE-38001085719")).Error?.Code);

        // Another document, a changed file.
        Assert.Equal("signature_document_mismatch", (await VerifyAsync(document: SignedElsewhere.PlainPdf("Other"))).Error?.Code);

        // A multi-valued name carries the identifier too, and the case of its letters decides nothing.
        using var joined = _authority.Issue(Person(Identifier.ToLowerInvariant(), joined: true), Now.AddYears(-1), Now.AddYears(1));
        _validator.Answer = Concluded(joined, EuropeanFinding.TotalPassed, null, EuropeanFinding.QualifiedSignature);
        Assert.Empty(_validator.Asked);
        (await VerifyAsync(SignedElsewhere.Pdf(_pdf, joined))).Ok();

        // Two serial numbers in one subject name nobody.
        using var twice = _authority.Issue(Person(Identifier, second: "PNOEE-38001085719"), Now.AddYears(-1), Now.AddYears(1));
        Assert.Equal("certificate_other_person", (await VerifyAsync(SignedElsewhere.Pdf(_pdf, twice))).Error?.Code);
    }

    [Theory]
    [InlineData("INDETERMINATE", "NO_CERTIFICATE_CHAIN_FOUND", "N/A")]
    [InlineData("TOTAL_PASSED", null, "AdESig-QC")]
    [InlineData("TOTAL_PASSED", null, "QESeal")]
    [InlineData("TOTAL_PASSED", null, null)]
    [InlineData("TOTAL_FAILED", "REVOKED", "QESig")]
    [InlineData("INDETERMINATE", "REVOKED_NO_POE", "Indeterminate QESig")]
    public async Task Anything_less_than_a_qualified_signature_is_refused_in_the_tools_words(string indication, string? subIndication, string? qualification)
    {
        _validator.Answer = Concluded(_signer, indication, subIndication, qualification);

        var refused = (await VerifyAsync()).Error;

        Assert.Equal((EuropeanSignatureVerifier.NotConfirmedCode, ErrorType.Validation), (refused?.Code, refused?.Type));
        Assert.Contains(string.Join(", ", new[] { indication, subIndication, qualification }.Where(static w => w is not null)), refused?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_conclusion_about_another_certificate_confirms_nothing()
    {
        using var other = _authority.Issue(Person(Identifier), Now.AddYears(-1), Now.AddYears(1));
        _validator.Answer = Concluded(other, EuropeanFinding.TotalPassed, null, EuropeanFinding.QualifiedSignature);
        Assert.Equal(EuropeanSignatureVerifier.NotConfirmedCode, (await VerifyAsync()).Error?.Code);

        // Nor does one that names no certificate, or a second signature of the same certificate the tool did not pass.
        _validator.Answer = ScriptedEuropeanValidator.Done("x", new EuropeanFinding(new string('a', 64), EuropeanFinding.TotalPassed, Qualification: EuropeanFinding.QualifiedSignature));
        Assert.Equal(EuropeanSignatureVerifier.NotConfirmedCode, (await VerifyAsync()).Error?.Code);

        var passed = new EuropeanFinding(new string('a', 64), EuropeanFinding.TotalPassed, Qualification: EuropeanFinding.QualifiedSignature, CertificateSha256: DigestOf(_signer));
        _validator.Answer = ScriptedEuropeanValidator.Done("x", passed, passed with { SignatureSha256 = new string('b', 64), Indication = "TOTAL_FAILED", SubIndication = "HASH_FAILURE" });
        Assert.Equal(EuropeanSignatureVerifier.NotConfirmedCode, (await VerifyAsync()).Error?.Code);
    }

    [Theory]
    [InlineData(EuropeanValidationResult.Unavailable, EuropeanSignatureVerifier.UnavailableCode, ErrorType.Unavailable)]
    [InlineData(EuropeanValidationResult.Busy, EuropeanSignatureVerifier.UnavailableCode, ErrorType.Unavailable)]
    [InlineData(EuropeanValidationResult.Refused, EuropeanSignatureVerifier.NotConfirmedCode, ErrorType.Validation)]
    public async Task A_service_that_gives_no_conclusion_accepts_nothing(EuropeanValidationResult result, string code, ErrorType type)
    {
        _validator.Answer = new EuropeanValidationAnswer(result);

        var refused = (await VerifyAsync()).Error;

        Assert.Equal((code, type), (refused?.Code, refused?.Type));
    }

    [Fact]
    public async Task What_may_pass_later_and_a_service_that_is_not_set_up_ask_to_try_again()
    {
        _validator.Answer = Concluded(_signer, "INDETERMINATE", "TRY_LATER", "Indeterminate QESig");
        var later = (await VerifyAsync()).Error;
        Assert.Equal(EuropeanSignatureVerifier.UnavailableCode, later?.Code);
        Assert.NotNull(later?.RetryAfter);

        _validator.IsConfigured = false;
        _validator.Asked.Clear();
        Assert.Equal(EuropeanSignatureVerifier.UnavailableCode, (await VerifyAsync()).Error?.Code);
        Assert.Empty(_validator.Asked);
    }

    [Fact]
    public async Task A_time_stamping_service_is_trusted_only_by_a_passed_qualified_time_stamp_of_its_certificate()
    {
        using var service = TimeStamps.Service(_authority, Now);
        var digest = DigestOf(service);
        var signature = new EuropeanFinding(new string('a', 64), EuropeanFinding.TotalPassed, Qualification: EuropeanFinding.QualifiedSignature, CertificateSha256: DigestOf(_signer));

        async Task<CertificateTrustResult> JudgeAsync(params EuropeanTimeStamp[] stamps)
        {
            _validator.Answer = ScriptedEuropeanValidator.Done("x", signature with { Timestamps = stamps });
            return await new EuropeanTrust(_validator, _signed, TimeSpan.FromSeconds(5)).CheckAsync(service, [], Now, TestContext.Current.CancellationToken);
        }

        Assert.Equal(CertificateTrustResult.Trusted, await JudgeAsync(new EuropeanTimeStamp(EuropeanFinding.Passed, digest, EuropeanFinding.QualifiedTimeStamp)));
        Assert.Equal(CertificateTrustResult.Untrusted, await JudgeAsync(new EuropeanTimeStamp(EuropeanFinding.Passed, digest, "TSA")));
        Assert.Equal(CertificateTrustResult.Untrusted, await JudgeAsync(new EuropeanTimeStamp("INDETERMINATE", digest, EuropeanFinding.QualifiedTimeStamp)));
        Assert.Equal(CertificateTrustResult.Untrusted, await JudgeAsync(new EuropeanTimeStamp(EuropeanFinding.Passed, new string('c', 64), EuropeanFinding.QualifiedTimeStamp)));
        Assert.Equal(CertificateTrustResult.Untrusted, await JudgeAsync());

        // Nothing here is of the Ukrainian trust list, and nothing of such a file goes to the national library.
        var trust = new EuropeanTrust(_validator, _signed, TimeSpan.FromSeconds(5));
        Assert.True(trust.MayBeCarried(service));
        Assert.False(trust.IsListed(service));
        Assert.Empty(trust.AllListed());
        Assert.Equal(NationalSignatureResult.Unavailable, await NoNationalSignatures.Instance.VerifyAsync([], [], _signer, NationalSignaturePriority.High, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The SHA-256 of a certificate as the service writes it.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Lower-case hexadecimal digits.</returns>
    private static string DigestOf(X509Certificate2 certificate) => Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));

    /// <summary>
    /// An answer of the service with one conclusion about a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="indication">The indication.</param>
    /// <param name="subIndication">The sub-indication.</param>
    /// <param name="qualification">The qualification.</param>
    /// <returns>The answer.</returns>
    private static EuropeanValidationAnswer Concluded(X509Certificate2 certificate, string indication, string? subIndication, string? qualification)
        => ScriptedEuropeanValidator.Done("x", new EuropeanFinding(new string('a', 64), indication, subIndication, qualification, CertificateSha256: DigestOf(certificate)));

    /// <summary>
    /// The subject of a person's certificate as a provider in the EU writes it.
    /// </summary>
    /// <param name="identifier">The serial number of the subject.</param>
    /// <param name="joined">Whether the serial number shares a relative name with the given name.</param>
    /// <param name="second">A second serial number, or <see langword="null"/>.</param>
    /// <returns>The name.</returns>
    private static X500DistinguishedName Person(string identifier, bool joined = false, string? second = null)
    {
        // Written by hand: the builder of .NET makes no relative name of several attributes.
        List<(string Oid, string Value)[]> names = [[("2.5.4.6", "EE")], [("2.5.4.3", "MAASIKAS,MARI")], [("2.5.4.4", "MAASIKAS")]];
        if (joined)
        {
            names.Add([("2.5.4.42", "MARI"), ("2.5.4.5", identifier)]);
        }
        else
        {
            names.Add([("2.5.4.42", "MARI")]);
            names.Add([("2.5.4.5", identifier)]);
        }

        if (second is not null)
        {
            names.Add([("2.5.4.5", second)]);
        }

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            foreach (var attributes in names)
            {
                using (writer.PushSetOf())
                {
                    foreach (var (oid, value) in attributes)
                    {
                        using (writer.PushSequence())
                        {
                            writer.WriteObjectIdentifier(oid);
                            writer.WriteCharacterString(UniversalTagNumber.PrintableString, value);
                        }
                    }
                }
            }
        }

        return new X500DistinguishedName(writer.Encode());
    }

    /// <summary>
    /// Verifies a signed PDF as the signature of an invited person.
    /// </summary>
    /// <param name="signed">The signed file, else the signer's.</param>
    /// <param name="document">The document, else the PDF that was signed.</param>
    /// <param name="identifier">The identifier the author named.</param>
    /// <returns>The outcome.</returns>
    private Task<Result<EuropeanVerification>> VerifyAsync(byte[]? signed = null, byte[]? document = null, string identifier = Identifier)
        => new EuropeanSignatureVerifier(_validator, Options.Create(new EuropeanValidationOptions()), _pdfInspection, _xadesInspection).VerifyAsync(
            new SignatureEvidence(
                SignatureFormat.PAdES,
                document ?? _pdf,
                signed ?? _signed,
                null,
                Now.AddYears(-2),
                Now.AddMinutes(10),
                Now,
                string.Empty,
                Invited: new ExpectedSigner(null, null, EuropeanIdentifier: identifier)),
            TestContext.Current.CancellationToken);
}
