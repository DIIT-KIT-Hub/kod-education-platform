using System.Formats.Asn1;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// Real signatures made in the state app Дія — every format, type, level and algorithm it offers — verified the whole
/// way the server verifies a signature (<see cref="DocumentSignatureVerifier"/> with the IIT library and the bundled
/// trust list), and refused for other bytes and for an account with another taxpayer number. They need a qualified key,
/// so a person makes them once (<c>docs/signing-samples.md</c>) into <c>Fixtures/signed</c>, which git ignores: a real
/// signature names its signer and their taxpayer number. Until a sample is there the tests are skipped.
/// </summary>
[Collection(IitLibraryCollection.Name)]
public sealed partial class DiiaSampleTests : IDisposable
{
    /// <summary>
    /// Why the tests are skipped without samples.
    /// </summary>
    private const string MissingReason = "No samples of Дія: sign the files of tests/ODC.UnitTests/Modules/Documents/Fixtures as docs/signing-samples.md describes and save the signatures in Fixtures/signed.";

    /// <summary>
    /// The samples docs/signing-samples.md asks for (their names without the extension): every option of every list of Дія
    /// at least once.
    /// </summary>
    private static readonly string[] Expected =
    [
        "CAdES_detached_CAdES-BES", "CAdES_detached_CAdES-T", "CAdES_detached_CAdES-C", "CAdES_detached_CAdES-XLong",
        "CAdES_detached_CAdES-XLong-CSK", "CAdES_enveloped_CAdES-BES", "CAdES_detached_CAdES-BES_ГОСТ",
        "XAdES_detached_XAdES-B-B", "XAdES_detached_XAdES-B-T", "XAdES_detached_XAdES-B-LT", "XAdES_detached_XAdES-B-LTA",
        "XAdES_enveloped_XAdES-B-B", "XAdES_detached_XAdES-B-B_ГОСТ",
        "PAdES_-_PAdES-B-B", "PAdES_-_PAdES-B-T", "PAdES_-_PAdES-B-LT", "PAdES_-_PAdES-B-LTA",
        "ASiC-S_CAdES_CAdES-BES", "ASiC-S_CAdES_CAdES-XLong-CSK", "ASiC-S_XAdES_XAdES-B-B", "ASiC-S_XAdES_XAdES-B-LT",
        "ASiC-E_CAdES_CAdES-BES", "ASiC-E_CAdES_CAdES-XLong-CSK", "ASiC-E_XAdES_XAdES-B-B", "ASiC-E_XAdES_XAdES-B-LT",
        "ASiC-E_XAdES_XAdES-B-LTA",
    ];

    /// <summary>
    /// The content root (the trust list copy, the library's store).
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// An authority the samples have nothing to do with: the trust of SHA-2 certificates is not under test.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="DiiaSampleTests"/> class with the bundled trust list.
    /// </summary>
    public DiiaSampleTests()
    {
        var bundled = Directory.CreateDirectory(Path.Combine(_folder.Path, "wwwroot", "lib", "eusign", "data")).FullName;
        foreach (var name in new[] { "CAs.json", "CACertificates.p7b" })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "TrustList", name), Path.Combine(bundled, name));
        }
    }

    /// <summary>
    /// Gets the samples in the folder by file name (one row with an empty name when there is none, so the theory runs
    /// and skips).
    /// </summary>
    public static TheoryData<string> Samples
    {
        get
        {
            var names = Directory.Exists(SignedFolder())
                ? Directory.EnumerateFiles(SignedFolder()).Select(Path.GetFileName).OfType<string>().Where(static n => !n.StartsWith('.')).Order(StringComparer.Ordinal).ToList()
                : [];
            return names.Count == 0 ? new TheoryData<string>(string.Empty) : new TheoryData<string>(names);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _authority.Dispose();
        _folder.Dispose();
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void A_signature_made_in_diia_is_verified_as_its_signers_and_refused_for_anything_else(string name)
    {
        if (name.Length == 0)
        {
            Assert.Skip(MissingReason);
            return;
        }

        var sample = Sample.Read(name);
        var signed = File.ReadAllBytes(Path.Combine(SignedFolder(), name));
        var certificate = SignerOf(signed);
        Assert.True(certificate is not null, $"{name}: no certificate with a taxpayer number in the file.");
        var taxNumber = DocumentSignatureVerifier.TaxNumberOf(certificate)!;

        var library = Library();
        var (_, ready, detail) = library.State();
        Assert.True(ready, detail);
        var verifier = new DocumentSignatureVerifier(_authority.Trust, library, new PdfInspection(PdfLimits.Default));

        var verified = verifier.Verify(sample.Evidence(signed, taxNumber));
        Assert.True(verified.IsSuccess, $"{name}: {verified.Error?.Code}: {verified.Error?.Message}");
        Assert.Equal(SignatureCheck.Server, verified.Value!.Check);
        Assert.Equal(certificate!.SerialNumber, verified.Value.Certificate.SerialNumber, StringComparer.OrdinalIgnoreCase);

        // The same signature is refused for other bytes and for an account with another taxpayer number.
        Assert.False(verifier.Verify(sample.Changed().Evidence(signed, taxNumber)).IsSuccess, $"{name}: accepted for other bytes.");
        Assert.Equal("certificate_other_person", verifier.Verify(sample.Evidence(signed, taxNumber == "1234567899" ? "3000011113" : "1234567899")).Error?.Code);
    }

    [Fact]
    public void Every_option_of_diia_has_a_sample()
    {
        var present = Directory.Exists(SignedFolder())
            ? Directory.EnumerateFiles(SignedFolder()).Select(static f => Path.GetFileNameWithoutExtension(f)).ToHashSet(StringComparer.Ordinal)
            : [];
        if (present.Count == 0)
        {
            Assert.Skip(MissingReason);
            return;
        }

        Assert.Equal([], Expected.Where(e => !present.Contains(e)).ToArray());
    }

    /// <summary>
    /// The folder of the samples.
    /// </summary>
    /// <returns>The path.</returns>
    private static string SignedFolder() => Path.Combine(Fixtures(), "signed");

    /// <summary>
    /// The folder of the files to sign.
    /// </summary>
    /// <returns>The path.</returns>
    private static string Fixtures() => Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "ODC.UnitTests", "Modules", "Documents", "Fixtures");

    /// <summary>
    /// The signer's certificate a signature file carries: the first certificate with a taxpayer number in a CMS
    /// signature, an XML signature, a PDF's signature dictionaries or the entries of a container.
    /// </summary>
    /// <param name="file">The signature file.</param>
    /// <returns>The certificate, or <see langword="null"/>.</returns>
    private static X509Certificate2? SignerOf(byte[] file)
        => CertificatesIn(file, 0).FirstOrDefault(static c => DocumentSignatureVerifier.TaxNumberOf(c) is not null);

    /// <summary>
    /// The certificates a file carries, whatever its format.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="depth">How deep inside containers it is.</param>
    /// <returns>The certificates.</returns>
    private static IEnumerable<X509Certificate2> CertificatesIn(byte[] file, int depth)
    {
        if (Cms(file) is { } cms)
        {
            return cms.Certificates.Cast<X509Certificate2>();
        }

        if (depth == 0 && file is [(byte)'P', (byte)'K', ..])
        {
            using var zip = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
            var found = new List<X509Certificate2>();
            foreach (var entry in zip.Entries.Where(static e => e.FullName.StartsWith("META-INF/", StringComparison.Ordinal)))
            {
                using var stream = entry.Open();
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                found.AddRange(CertificatesIn(bytes.ToArray(), depth + 1));
            }

            return found;
        }

        if (file is [(byte)'%', (byte)'P', (byte)'D', (byte)'F', ..])
        {
            return PdfContents().Matches(Encoding.Latin1.GetString(file))
                .Select(static m => Cms(Convert.FromHexString(m.Groups[1].Value)))
                .OfType<SignedCms>()
                .SelectMany(static c => c.Certificates.Cast<X509Certificate2>())
                .ToList();
        }

        if (XadesSignature.Load(file) is { } xml)
        {
            return xml.GetElementsByTagName("*").OfType<System.Xml.XmlElement>()
                .Where(static e => e.LocalName is "X509Certificate" or "EncapsulatedX509Certificate")
                .Select(static e => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(string.Concat(e.InnerText.Where(static c => !char.IsWhiteSpace(c))))))
                .ToList();
        }

        return [];
    }

    /// <summary>
    /// Decodes a CMS signature, leaving out the padding after it (a PDF's contents are padded with zeros).
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The signature, or <see langword="null"/>.</returns>
    private static SignedCms? Cms(byte[] bytes)
    {
        try
        {
            var encoded = new AsnReader(bytes, AsnEncodingRules.BER).ReadEncodedValue();
            var cms = new SignedCms();
            cms.Decode(encoded.Span);
            return cms;
        }
        catch (Exception e) when (e is CryptographicException or AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The contents of a PDF's signature dictionaries.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"/Contents\s*<([0-9A-Fa-f]+)>", RegexOptions.CultureInvariant)]
    private static partial Regex PdfContents();

    /// <summary>
    /// The IIT library on the test folder with the bundled trust list, no revocation check and no download (a sample is
    /// checked at the moment it was signed, whenever the test runs).
    /// </summary>
    /// <returns>The verifier.</returns>
    private IitSignatureVerifier Library()
    {
        var options = Options.Create(new SigningOptions { CheckRevocation = false, Iit = new IitOptions { StorePath = "iit" }, TrustList = { CacheFolder = "cache", RefreshInterval = TimeSpan.Zero } });
        var environment = new WebEnvironment(_folder.Path);
        return new IitSignatureVerifier(new TrustListStore(environment, options, new RecordingLogger<TrustListStore>()), options, environment, new RecordingLogger<IitSignatureVerifier>());
    }

    /// <summary>
    /// What a sample signs, read from its name (<c>&lt;format&gt;_&lt;type&gt;_&lt;level&gt;[_&lt;algorithm&gt;]</c>):
    /// <c>sample.pdf</c> for PAdES, <c>sample.txt</c> with <c>sample-2.txt</c> for ASiC-E, <c>sample.txt</c> otherwise.
    /// </summary>
    /// <param name="Format">The format.</param>
    /// <param name="Files">The signed files with their names.</param>
    private sealed record Sample(SignatureFormat Format, IReadOnlyList<(string Name, byte[] Data)> Files)
    {
        /// <summary>
        /// Reads what a sample signs from its name.
        /// </summary>
        /// <param name="name">The file name.</param>
        /// <returns>The sample.</returns>
        public static Sample Read(string name)
        {
            var format = name.Split('_')[0] switch
            {
                "CAdES" => SignatureFormat.CAdES,
                "XAdES" => SignatureFormat.XAdES,
                "PAdES" => SignatureFormat.PAdES,
                "ASiC-S" => SignatureFormat.AsicS,
                "ASiC-E" => SignatureFormat.AsicE,
                _ => throw new InvalidOperationException($"{name}: the name does not begin with a format of docs/signing-samples.md."),
            };
            string[] files = format switch
            {
                SignatureFormat.PAdES => ["sample.pdf"],
                SignatureFormat.AsicE => ["sample.txt", "sample-2.txt"],
                _ => ["sample.txt"],
            };
            return new Sample(format, [.. files.Select(static f => (f, File.ReadAllBytes(Path.Combine(Fixtures(), f))))]);
        }

        /// <summary>
        /// The same files with the last one changed.
        /// </summary>
        /// <returns>The sample.</returns>
        public Sample Changed() => this with { Files = [.. Files.SkipLast(1), (Files[^1].Name, [.. Files[^1].Data, (byte)'!'])] };

        /// <summary>
        /// What the server checks the signature against: the files, any time since the trust list's CAs began, the
        /// account's number.
        /// </summary>
        /// <param name="signed">The signature file.</param>
        /// <param name="taxNumber">The taxpayer number of the account.</param>
        /// <returns>The evidence.</returns>
        public SignatureEvidence Evidence(byte[] signed, string taxNumber)
        {
            var now = DateTimeOffset.UtcNow;
            return new SignatureEvidence(
                Format,
                Files[0].Data,
                signed,
                null,
                new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
                now.AddDays(1),
                now,
                taxNumber,
                Files: Files.Count > 1 ? [.. Files.Select(static f => (ReadOnlyMemory<byte>)f.Data)] : null,
                FileNames: [.. Files.Select(static f => f.Name)]);
        }
    }
}
