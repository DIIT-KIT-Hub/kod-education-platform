using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The archive time-stamps of XAdES signatures (<c>xadesv141:ArchiveTimeStamp</c>, ETSI EN 319 132-1 §5.5.2): what each must stamp,
/// against the same bytes put together part by part by the fixture, and that only a time-stamp over them raises the level.
/// </summary>
public sealed class XadesArchiveTests : IDisposable
{
    /// <summary>
    /// The moment of the checks.
    /// </summary>
    private static readonly DateTimeOffset Now = DocumentWorld.Start;

    /// <summary>
    /// The signed file.
    /// </summary>
    private static readonly (string Name, byte[] Data)[] Files = [("наказ.txt", Encoding.UTF8.GetBytes("Наказ № 1"))];

    /// <summary>
    /// The trusted test authority.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The structure checks of signed PDFs (unused by XML, needed by the verifier).
    /// </summary>
    private readonly PdfInspection _pdf = new(PdfLimits.Default);

    /// <summary>
    /// The XML checks within their limits.
    /// </summary>
    private readonly XadesInspection _xml = new(XadesLimits.Default);

    /// <summary>
    /// The signer's certificate.
    /// </summary>
    private readonly X509Certificate2 _signer;

    /// <summary>
    /// The time-stamping service.
    /// </summary>
    private readonly X509Certificate2 _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="XadesArchiveTests"/> class.
    /// </summary>
    public XadesArchiveTests()
    {
        _signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));
        _service = TimeStamps.Service(_authority, Now);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _signer.Dispose();
        _service.Dispose();
        _authority.Dispose();
        _pdf.Dispose();
        _xml.Dispose();
    }

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, true)]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    public void The_bytes_of_an_archive_time_stamp_are_those_of_the_standard(bool enveloping, bool base64, bool withoutKeyInfo, bool exclusive)
    {
        var options = new XadesOptions
        {
            Enveloping = enveloping,
            Base64 = base64,
            WithoutKeyInfo = withoutKeyInfo,
            SigningTime = Now.AddMinutes(-1),
            Unsigned = "<xades:CompleteCertificateRefs>\n <!-- a comment --><xades:CertRefs/></xades:CompleteCertificateRefs>",
            MoreObjects = "<ds:Object>ще один об'єкт</ds:Object><ds:Object Id=\"last\"/>",
        };
        var file = Signed(options);
        var token = TimeStamps.Token("a"u8.ToArray(), _service, Now);

        // For a time-stamp yet to come, and for one that stands between unsigned properties.
        Assert.Equal(XadesFixture.ArchiveInput(file, Files, exclusive, options), InputOf(file, null, exclusive));
        var twice = XadesFixture.WithArchiveStamp(XadesFixture.WithArchiveStamp(file, token, exclusive), token, exclusive);
        Assert.Equal(XadesFixture.ArchiveInput(twice, Files, exclusive, options, before: 1), InputOf(twice, 0, exclusive));
        Assert.Equal(XadesFixture.ArchiveInput(twice, Files, exclusive, options, before: 2), InputOf(twice, 1, exclusive));
        Assert.NotEqual(InputOf(twice, 0, exclusive), InputOf(twice, 1, exclusive));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_time_stamp_over_these_bytes_raises_the_level(bool exclusive)
    {
        var file = LongTerm();
        var input = XadesFixture.ArchiveInput(file, Files, exclusive);
        string? LevelOf(byte[] signed) => Verify(signed).Level;
        byte[] Archived(byte[] data) => XadesFixture.WithArchiveStamp(file, TimeStamps.Token(data, _service, Now), exclusive);

        Assert.Equal("B-LT", LevelOf(file));
        Assert.Equal("B-LTA", LevelOf(Archived(input)));

        // Over other bytes, or over the bytes of the other canonicalization, it is no archive time-stamp; nothing is refused for it.
        Assert.Equal("B-LT", LevelOf(Archived("інше"u8.ToArray())));
        Assert.Equal("B-LT", LevelOf(Archived(XadesFixture.ArchiveInput(file, Files, !exclusive))));

        // Nor one of a service nobody recognises, nor one of the earlier namespace.
        using var stranger = new TestAuthority("Чужий ЦСК");
        using var foreign = TimeStamps.Service(stranger, Now);
        Assert.Equal("B-LT", LevelOf(XadesFixture.WithArchiveStamp(file, TimeStamps.Token(input, foreign, Now), exclusive)));
        Assert.Equal("B-LT", LevelOf(XadesFixture.WithArchiveStamp(file, TimeStamps.Token(input, _service, Now), exclusive, XadesFixture.XadesNamespace)));
    }

    [Fact]
    public void A_property_added_after_the_time_stamp_is_not_covered_and_one_changed_before_it_is()
    {
        var file = LongTerm();
        var archived = XadesFixture.WithArchiveStamp(file, TimeStamps.Token(XadesFixture.ArchiveInput(file, Files, exclusive: true), _service, Now), exclusive: true);
        var text = Encoding.UTF8.GetString(archived);

        var later = text.Replace("</a:ArchiveTimeStamp>", "</a:ArchiveTimeStamp><xades:CompleteCertificateRefs/>", StringComparison.Ordinal);
        Assert.Equal("B-LTA", Verify(Encoding.UTF8.GetBytes(later)).Level);

        var earlier = text.Replace("<xades:CertificateValues>", "<xades:CompleteCertificateRefs/><xades:CertificateValues>", StringComparison.Ordinal);
        Assert.Equal("B-LT", Verify(Encoding.UTF8.GetBytes(earlier)).Level);
    }

    /// <summary>
    /// A budget without the server's queue.
    /// </summary>
    /// <returns>The budget.</returns>
    private static XadesBudget Budget()
    {
        var budget = new XadesBudget(XadesLimits.Default, 1024, static _ => { });
        budget.Begin();
        return budget;
    }

    /// <summary>
    /// The bytes the server computes.
    /// </summary>
    /// <param name="file">The file of one signature.</param>
    /// <param name="stamp">The place of the time-stamp among the archive ones, or <see langword="null"/> for one yet to come.</param>
    /// <param name="exclusive">Whether it names the exclusive canonicalization (else none).</param>
    /// <returns>The bytes.</returns>
    private static byte[]? InputOf(byte[] file, int? stamp, bool exclusive)
    {
        var document = XadesDocument.Load(file, Budget());
        Assert.NotNull(document);
        var signature = XadesSignature.Read(document, Assert.Single(document.Signatures), 0);
        Assert.NotNull(signature);
        var binding = signature.Bind([.. Files.Select(static f => ((string?)f.Name, f.Data))]);
        Assert.NotNull(binding);
        return stamp is { } index
            ? signature.ReadArchiveStamp(binding, signature.ArchiveStamps[index])?.Covered
            : signature.ArchiveInput(binding, null, exclusive ? XadesArchive.CanonicalizationMethod() : null);
    }

    /// <summary>
    /// A standalone file of one signature.
    /// </summary>
    /// <param name="options">How to write it.</param>
    /// <returns>The file.</returns>
    private byte[] Signed(XadesOptions options) => XadesFixture.File(XadesFixture.Signature(_signer, Files, options));

    /// <summary>
    /// A signature with a time-stamp and the data that verifies its certificate.
    /// </summary>
    /// <returns>The file.</returns>
    private byte[] LongTerm()
    {
        var answer = Convert.ToBase64String(StatusFixture.Basic(_authority, _authority.Root, _signer, Now));
        return Signed(new XadesOptions
        {
            SigningTime = Now.AddMinutes(-2),
            Stamp = value => TimeStamps.Token(value, _service, Now.AddMinutes(-1)),
            Unsigned = $"<xades:CertificateValues><xades:EncapsulatedX509Certificate>{Convert.ToBase64String(_authority.Root.RawData)}</xades:EncapsulatedX509Certificate></xades:CertificateValues>"
                + $"<xades:RevocationValues><xades:OCSPValues><xades:EncapsulatedOCSPValue>{answer}</xades:EncapsulatedOCSPValue></xades:OCSPValues></xades:RevocationValues>",
        });
    }

    /// <summary>
    /// What the server finds in a signature of the document.
    /// </summary>
    /// <param name="signed">The signature file.</param>
    /// <returns>The signature.</returns>
    private VerifiedSignature Verify(byte[] signed)
    {
        var verifier = new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, _xml);
        return verifier.Verify(new SignatureEvidence(SignatureFormat.XAdES, Files[0].Data, signed, null, Now.AddDays(-1), Now.AddMinutes(10), Now, "1234567899", FileNames: [Files[0].Name])).Ok();
    }
}
