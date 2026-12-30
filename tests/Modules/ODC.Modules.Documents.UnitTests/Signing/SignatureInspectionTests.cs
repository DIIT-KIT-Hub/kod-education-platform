using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The verdicts on signatures made outside the cabinet: what a time-stamp proves, what stays open without one, and that a
/// signature which does not match is never told as valid.
/// </summary>
public sealed class SignatureInspectionTests : IDisposable
{
    /// <summary>
    /// The signed document.
    /// </summary>
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("Договір № 7");

    /// <summary>
    /// The moment of the checks.
    /// </summary>
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    /// <summary>
    /// The trusted test authority.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The structure checks of signed PDFs.
    /// </summary>
    private readonly PdfInspection _pdf = new(PdfLimits.Default);

    /// <summary>
    /// The XML checks within their limits.
    /// </summary>
    private readonly XadesInspection _xml = new(XadesLimits.Default);

    /// <inheritdoc />
    public void Dispose()
    {
        _authority.Dispose();
        _pdf.Dispose();
        _xml.Dispose();
    }

    [Fact]
    public async Task A_certificate_in_force_without_a_time_stamp_leaves_the_time_unproven()
    {
        using var signer = Signer(Now.AddYears(-1), Now.AddYears(1));

        var found = await OnlyAsync(SignedElsewhere.Cades(Content, detached: false, signer));

        Assert.Equal((ImportVerdict.ValidNoTimeProof, ImportReason.None, ImportTimeSource.SignatureAttribute), (found.Verdict, found.Reason, found.TimeSource));
        Assert.True(found.IsConfirmed);
        Assert.Equal("******7899", found.Certificate.SubjectTaxId);
    }

    [Fact]
    public async Task An_expired_certificate_is_valid_only_with_a_time_stamp_of_when_it_was_in_force()
    {
        using var signer = Signer(Now.AddYears(-3), Now.AddYears(-1));
        var signature = SignedElsewhere.Cades(Content, detached: false, signer);

        var bare = await OnlyAsync(signature);
        Assert.Equal((ImportVerdict.Indeterminate, ImportReason.NotInForce), (bare.Verdict, bare.Reason));

        using var service = TimeStamps.Service(_authority, Now.AddYears(-2));
        var at = Now.AddYears(-2);
        var stamped = await OnlyAsync(SignedElsewhere.Stamp(signature, service, at));
        Assert.Equal((ImportVerdict.Valid, ImportReason.None, ImportTimeSource.TimeStamp), (stamped.Verdict, stamped.Reason, stamped.TimeSource));
        Assert.True(stamped.SignedAt is { } time && (time - at).Duration() < TimeSpan.FromSeconds(1));

        // A stamp put after the certificate had expired proves only that it was too late.
        using var late = TimeStamps.Service(_authority, Now);
        var after = await OnlyAsync(SignedElsewhere.Stamp(signature, late, Now.AddMonths(-1)));
        Assert.Equal((ImportVerdict.Indeterminate, ImportReason.NotInForce), (after.Verdict, after.Reason));
    }

    [Fact]
    public async Task The_same_file_is_judged_anew_as_time_passes()
    {
        using var signer = Signer(Now.AddYears(-1), Now.AddDays(1));
        var signature = SignedElsewhere.Cades(Content, detached: false, signer);

        Assert.Equal(ImportVerdict.ValidNoTimeProof, (await OnlyAsync(signature)).Verdict);
        Assert.Equal(ImportVerdict.Indeterminate, (await OnlyAsync(signature, now: Now.AddDays(2))).Verdict);
    }

    [Theory]
    [InlineData(CertificateTrustResult.Untrusted, ImportReason.UnknownIssuer)]
    [InlineData(CertificateTrustResult.Revoked, ImportReason.Revoked)]
    [InlineData(CertificateTrustResult.RevocationUnknown, ImportReason.StatusUnknown)]
    public async Task What_the_authorities_do_not_confirm_settles_nothing(object answer, object reason)
    {
        using var signer = Signer(Now.AddYears(-1), Now.AddYears(1));
        var signature = SignedElsewhere.Cades(Content, detached: false, signer);

        var found = await OnlyAsync(signature, trust: new FixedTrust((CertificateTrustResult)answer));

        Assert.Equal((ImportVerdict.Indeterminate, (ImportReason)reason), (found.Verdict, found.Reason));
    }

    [Fact]
    public async Task A_certificate_that_is_not_qualified_is_told()
    {
        using var signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), qualified: false);

        var found = await OnlyAsync(SignedElsewhere.Cades(Content, detached: false, signer));

        Assert.Equal((ImportVerdict.Indeterminate, ImportReason.NotQualified), (found.Verdict, found.Reason));
    }

    [Fact]
    public async Task A_separate_signature_needs_its_own_original()
    {
        using var signer = Signer(Now.AddYears(-1), Now.AddYears(1));
        var signature = SignedElsewhere.Cades(Content, detached: true, signer);

        Assert.Equal(DocumentSignatureVerifier.OriginalMissingCode, (await InspectAsync(signature)).Error?.Code);

        var right = (await InspectAsync(signature, new InspectedFile("contract.txt", Content))).Ok();
        Assert.Equal("contract.txt", Assert.Single(right.Files).Name);
        Assert.Equal(ImportVerdict.ValidNoTimeProof, Assert.Single(right.Signatures).Verdict);

        var wrong = (await InspectAsync(signature, new InspectedFile("other.txt", Encoding.UTF8.GetBytes("Інше")))).Ok();
        var found = Assert.Single(wrong.Signatures);
        Assert.Equal((ImportVerdict.Invalid, ImportReason.DoesNotMatch, false), (found.Verdict, found.Reason, found.IsConfirmed));
    }

    [Fact]
    public async Task A_container_is_opened_and_every_signature_of_it_judged()
    {
        using var first = Signer(Now.AddYears(-1), Now.AddYears(1));
        using var second = _authority.Issue(TestAuthority.Person("Косач", "Лариса Петрівна", "3000011113"), Now.AddYears(-3), Now.AddYears(-1));
        var container = SignedElsewhere.Asic("contract.txt", Content, SignedElsewhere.Cades(Content, detached: true, first, second));

        var read = (await InspectAsync(container, name: "contract.asics")).Ok();

        Assert.Equal(SignatureFormat.AsicS, read.Format);
        Assert.Equal(Content, Assert.Single(read.Files).Content);
        Assert.Equal([ImportVerdict.ValidNoTimeProof, ImportVerdict.Indeterminate], read.Signatures.Select(static s => s.Verdict).Order());
    }

    [Fact]
    public async Task A_container_that_carries_more_than_its_entries_is_not_imported_r3_d03()
    {
        using var signer = Signer(Now.AddYears(-1), Now.AddYears(1));
        var container = SignedElsewhere.Asic("contract.txt", Content, SignedElsewhere.Cades(Content, detached: true, signer));
        byte[] commented = [.. container[..^2], 4, 0, .. "void"u8];

        Assert.True((await InspectAsync(container, name: "contract.asics")).IsSuccess);
        Assert.Equal("signature_container", (await InspectAsync(commented, name: "contract.asics")).Error?.Code);
    }

    [Theory]
    [InlineData("mimetype=application/vnd.etsi.asic-s+zip", null)]
    [InlineData("mimetype=application/vnd.etsi.asic-e+zip", "signature_container")]
    [InlineData("mimetype=application/vnd.etsi.asic-s+zip!", "signature_container")]
    public async Task A_container_may_name_its_own_media_type_in_its_comment_r3_e04(string comment, string? code)
    {
        using var signer = Signer(Now.AddYears(-1), Now.AddYears(1));
        var container = SignedElsewhere.Asic("contract.txt", Content, SignedElsewhere.Cades(Content, detached: true, signer));
        byte[] commented = [.. container[..^2], (byte)comment.Length, 0, .. Encoding.ASCII.GetBytes(comment)];

        Assert.Equal(code, (await InspectAsync(commented, name: "contract.asics")).Error?.Code);
    }

    [Fact]
    public async Task A_signed_pdf_shows_all_its_signatures()
    {
        using var first = Signer(Now.AddYears(-1), Now.AddYears(1));
        using var second = _authority.Issue(TestAuthority.Person("Косач", "Лариса Петрівна", "3000011113"), Now.AddYears(-1), Now.AddYears(1));

        var read = (await InspectAsync(SignedElsewhere.Pdf(SignedElsewhere.PlainPdf(), first, second), name: "contract.pdf")).Ok();

        Assert.Equal(SignatureFormat.PAdES, read.Format);
        Assert.Equal([ImportVerdict.ValidNoTimeProof, ImportVerdict.ValidNoTimeProof], read.Signatures.Select(static s => s.Verdict));
        Assert.Equal(DocumentSignatureVerifier.NoSignaturesCode, (await InspectAsync(SignedElsewhere.PlainPdf(), name: "plain.pdf")).Error?.Code);
    }

    [Fact]
    public async Task A_file_beyond_the_limit_of_signatures_or_that_is_no_signature_is_refused()
    {
        using var signer = Signer(Now.AddYears(-1), Now.AddYears(1));
        var many = SignedElsewhere.Cades(Content, detached: false, [.. Enumerable.Repeat(signer, DocumentSignatureVerifier.MaxInspectedSignatures + 1)]);

        Assert.Equal(DocumentSignatureVerifier.TooManySignaturesCode, (await InspectAsync(many)).Error?.Code);
        Assert.Equal("signature_unreadable", (await InspectAsync([1, 2, 3])).Error?.Code);
    }

    /// <summary>
    /// Issues a qualified certificate.
    /// </summary>
    /// <param name="from">The beginning of its life.</param>
    /// <param name="to">The end of its life.</param>
    /// <returns>The certificate with its key.</returns>
    private X509Certificate2 Signer(DateTimeOffset from, DateTimeOffset to) => _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), from, to);

    /// <summary>
    /// Inspects a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="original">The original beside it.</param>
    /// <param name="name">Its name.</param>
    /// <param name="now">The moment of the check (now when null).</param>
    /// <param name="trust">The trust (that of the test authority when null).</param>
    /// <returns>What it holds.</returns>
    private async Task<Result<InspectedContainer>> InspectAsync(byte[] file, InspectedFile? original = null, string name = "contract.txt.p7s", DateTimeOffset? now = null, ICertificateTrust? trust = null)
        => await new DocumentSignatureVerifier(trust ?? _authority.Trust, new NoNationalLibrary(), _pdf, _xml)
            .InspectAsync(new SignedContainer(name, file, original, now ?? Now), TestContext.Current.CancellationToken);

    /// <summary>
    /// Inspects a file of one signature.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="now">The moment of the check.</param>
    /// <param name="trust">The trust.</param>
    /// <returns>The signature.</returns>
    private async Task<ImportedSignatureFindings> OnlyAsync(byte[] file, DateTimeOffset? now = null, ICertificateTrust? trust = null)
        => Assert.Single((await InspectAsync(file, now: now, trust: trust)).Ok().Signatures);

    /// <summary>
    /// A trust that answers the same of every certificate.
    /// </summary>
    /// <param name="answer">The answer.</param>
    private sealed class FixedTrust(CertificateTrustResult answer) : ICertificateTrust
    {
        /// <inheritdoc />
        public Task<CertificateTrustResult> CheckAsync(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at, CancellationToken cancellationToken) => Task.FromResult(answer);

        /// <inheritdoc />
        public bool MayBeCarried(X509Certificate2 certificate) => true;

        /// <inheritdoc />
        public bool IsListed(X509Certificate2 certificate) => false;

        /// <inheritdoc />
        public X509Certificate2Collection AllListed() => [];
    }
}
