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

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// Real signatures of every format, type, level and algorithm of a qualified signature the cabinet offers — made with a
/// qualified key by the IIT library the cabinet ships, and a second signature appended to every cumulative one with
/// either algorithm — verified the whole way the server verifies a signature (<see cref="DocumentSignatureVerifier"/> with the
/// IIT library and the bundled trust list), and refused for other bytes and for an account with another taxpayer
/// number. A person makes them once with their key (<c>docs/signing-samples.md</c>: the signing tool) into
/// <c>Fixtures/signed</c>, which git ignores: a real signature names its signer and their taxpayer number. The
/// repository keeps them only encrypted (<c>Fixtures/signing-samples.enc</c>, <c>tools/SigningSamples/archive.mjs</c>);
/// the build server decrypts them with the repository secret and then these tests must run
/// (<see cref="Required.SkipWithoutSigningSamples"/>). Until a sample is there they are skipped.
/// </summary>
[Collection(IitLibraryCollection.Name)]
public sealed partial class SignatureSampleTests : IDisposable
{
    /// <summary>
    /// Why the tests are skipped without samples.
    /// </summary>
    private const string MissingReason = "No signed samples: run the signing tool of docs/signing-samples.md with a qualified key (it writes them into tests/Modules/ODC.Modules.Documents.UnitTests/Fixtures/signed), or unpack the repository's archive with its key (SIGNING_SAMPLES_KEY=… node tools/SigningSamples/archive.mjs unpack).";

    /// <summary>
    /// The samples docs/signing-samples.md lists (their names without the extension): every option the cabinet offers
    /// with both algorithms, and two appended signatures on every cumulative one.
    /// </summary>
    private static readonly string[] Expected = [.. Matrix()];

    /// <summary>
    /// The content root (the trust list copy, the library's store).
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// What the IIT library logged (its errors name why a signature could not be verified).
    /// </summary>
    private readonly RecordingLogger<IitSignatureVerifier> _libraryLog = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureSampleTests"/> class with the bundled trust list.
    /// </summary>
    public SignatureSampleTests()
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
        _folder.Dispose();
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task A_real_signature_is_verified_as_its_signers_and_refused_for_anything_else(string name)
    {
        if (name.Length == 0)
        {
            Required.SkipWithoutSigningSamples("signed", MissingReason);
            return;
        }

        var sample = Sample.Read(name);
        var signed = File.ReadAllBytes(Path.Combine(SignedFolder(), name));
        var certificate = SignerOf(signed);
        Assert.True(certificate is not null, $"{name}: no certificate with a taxpayer number in the file.");
        var taxNumber = DocumentSignatureVerifier.TaxNumberOf(certificate)!;

        var store = Store();
        var library = Library(store);
        var (_, ready, detail) = await library.StateAsync(TestContext.Current.CancellationToken);
        Assert.True(ready, detail);
        var verifier = new DocumentSignatureVerifier(new BundledTrust(store.Current), library, new PdfInspection(PdfLimits.Default), new XadesInspection(XadesLimits.Default));

        // The certificate's status is not asked for (CheckRevocation is off in Library()): a sample is checked at the
        // moment it was signed. The library itself still asks the provider's OCSP server about a XAdES signature without
        // validation data (levels B-B and B-T), offline or not: while that server is silent these samples fail as
        // signature_unverifiable, and the message ends with the library's error 0x0051.
        var verified = verifier.Verify(sample.Evidence(signed, taxNumber));
        Assert.True(verified.IsSuccess, $"{name}: {verified.Error?.Code}: {verified.Error?.Message} {string.Join("; ", _libraryLog.Messages)}");
        Assert.Equal(SignatureCheck.Server, verified.Value.Check);
        Assert.Equal(certificate.SerialNumber, verified.Value.Certificate.SerialNumber, StringComparer.OrdinalIgnoreCase);

        // The level is read from the signature itself and is the one the file was signed at (audit SIG-02): a route of that
        // level takes it, and one of a higher level does not.
        var level = LevelOf(name);
        Assert.Equal(level, verified.Value.Level);
        var levels = SignatureChain.LevelsOf(level.StartsWith('B') && level != "BES" ? SignatureFormat.XAdES : SignatureFormat.CAdES);
        foreach (var required in levels)
        {
            var answer = verifier.Verify(sample.Evidence(signed, taxNumber) with { Level = required });
            Assert.Equal(SignatureChain.IsAtLeast(level, required) ? null : "signature_level", answer.Error?.Code);
        }

        // A CAdES signature of level T and above carries a signature time-stamp of the national algorithms: its time,
        // which the IIT library verified, is the signing time, never the signer's clock (review L12).
        var stamped = StampTimes(signed);
        if (name.EndsWith(".p7s", StringComparison.Ordinal) && !name.Contains("CAdES-BES", StringComparison.Ordinal))
        {
            Assert.True(stamped.Count > 0, $"{name}: no signature time-stamp of the national algorithms.");
            Assert.Contains(verified.Value.SignedAt, stamped);
        }

        // The same signature is refused for other bytes (an appended one also over a version that already holds it) and for an
        // account with another taxpayer number.
        Assert.False(verifier.Verify(sample.Changed().Evidence(signed, taxNumber)).IsSuccess, $"{name}: accepted for other bytes.");
        if (sample.Previous is not null)
        {
            Assert.False(verifier.Verify((sample with { Previous = signed }).Evidence(signed, taxNumber)).IsSuccess, $"{name}: accepted after another previous version.");
        }

        Assert.Equal("certificate_other_person", verifier.Verify(sample.Evidence(signed, taxNumber == "1234567899" ? "3000011113" : "1234567899")).Error?.Code);

        // Every sample is of ДСТУ 4145: a route for recipients in the EU takes none, whatever its format and level.
        Assert.Equal("signature_algorithm_international", verifier.Verify(sample.Evidence(signed, taxNumber) with { International = true }).Error?.Code);
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task A_real_signed_file_can_be_imported_and_a_changed_one_cannot(string name)
    {
        if (name.Length == 0)
        {
            Required.SkipWithoutSigningSamples("signed", MissingReason);
            return;
        }

        var sample = Sample.Read(name);
        var signed = await File.ReadAllBytesAsync(Path.Combine(SignedFolder(), name), TestContext.Current.CancellationToken);
        var isBeside = sample.Format is SignatureFormat.CAdES or SignatureFormat.XAdES;
        if (sample.Format == SignatureFormat.XAdES && sample.Files.Count > 1)
        {
            // A XAdES file over several files beside it: an import pairs a signature with one original.
            return;
        }

        var certificate = SignerOf(signed);
        Assert.True(certificate is not null, $"{name}: no certificate with a taxpayer number in the file.");
        var store = Store();
        var library = Library(store);
        var inspector = new DocumentSignatureVerifier(new BundledTrust(store.Current), library, new PdfInspection(PdfLimits.Default), new XadesInspection(XadesLimits.Default));

        // Judged while the certificate is in force: what a later moment changes is a matter of the clock, not of the sample.
        var now = new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero).AddDays(-1);
        var original = isBeside ? new InspectedFile(sample.Files[0].Name, sample.Files[0].Data) : null;
        var read = await inspector.InspectAsync(new SignedContainer(name, signed, original, now), TestContext.Current.CancellationToken);

        Assert.True(read.IsSuccess, $"{name}: {read.Error?.Code}: {read.Error?.Message} {string.Join("; ", _libraryLog.Messages)}");
        var found = read.Ok();
        Assert.Equal(sample.Format, found.Format);
        Assert.Equal(sample.Previous is null ? 1 : 2, found.Signatures.Count);
        Assert.All(found.Signatures, s => Assert.True(s.IsConfirmed, $"{name}: {s.Verdict} {s.Reason}"));

        if (original is not null)
        {
            var other = original with { Content = [.. original.Content, (byte)'!'] };
            var changed = await inspector.InspectAsync(new SignedContainer(name, signed, other, now), TestContext.Current.CancellationToken);
            Assert.True(!changed.IsSuccess || changed.Value.Signatures.All(static s => !s.IsConfirmed), $"{name}: confirmed for other bytes.");
        }
    }

    [Fact]
    public void Every_signature_option_has_a_sample()
    {
        var present = Directory.Exists(SignedFolder())
            ? Directory.EnumerateFiles(SignedFolder()).Select(static f => Path.GetFileNameWithoutExtension(f)).ToHashSet(StringComparer.Ordinal)
            : [];
        if (present.Count == 0)
        {
            Required.SkipWithoutSigningSamples("signed", MissingReason);
            return;
        }

        Assert.Equal([], Expected.Where(e => !present.Contains(e)).ToArray());
    }

    /// <summary>
    /// The names of every sample (<c>&lt;format&gt;_&lt;type&gt;_&lt;level&gt;[_ГОСТ][+ДСТУ|+ГОСТ]</c>): CAdES detached
    /// and enveloped, XAdES detached (one file and two) and enveloped (inside an XML document), PAdES, ASiC-S and ASiC-E
    /// of one file (a document's container) with CAdES or XAdES inside, each at every level with «ДСТУ 4145 з ДСТУ 7564»
    /// and «ДСТУ 4145 з ГОСТ 34.311»; ASiC-E of two files (the signing tool); every cumulative one (CAdES, PAdES,
    /// ASiC-E: the library appends nothing to XAdES and ASiC-S) also with a second signature of either algorithm
    /// appended (<c>+ДСТУ</c>, <c>+ГОСТ</c>).
    /// </summary>
    /// <returns>The names.</returns>
    private static IEnumerable<string> Matrix()
    {
        string[] cades = ["CAdES-BES", "CAdES-T", "CAdES-C", "CAdES-XLong", "CAdES-XLong-CSK"];
        string[] baseline = ["B-B", "B-T", "B-LT", "B-LTA"];
        foreach (var algorithm in new[] { string.Empty, "_ГОСТ" })
        {
            foreach (var type in new[] { "detached", "detached-2", "enveloped" })
            {
                foreach (var level in baseline)
                {
                    yield return $"XAdES_{type}_XAdES-{level}{algorithm}";
                }
            }

            foreach (var level in cades)
            {
                yield return $"ASiC-E_CAdES_{level}{algorithm}";
            }

            foreach (var level in baseline)
            {
                yield return $"ASiC-E_XAdES_XAdES-{level}{algorithm}";
                yield return $"ASiC-S_XAdES_XAdES-{level}{algorithm}";
            }

            foreach (var level in cades)
            {
                yield return $"ASiC-S_CAdES_{level}{algorithm}";
            }

            List<string> cumulative = [];
            foreach (var level in cades)
            {
                cumulative.AddRange([$"CAdES_detached_{level}{algorithm}", $"CAdES_enveloped_{level}{algorithm}", $"ASiC-E_CAdES-1_{level}{algorithm}"]);
            }

            foreach (var level in baseline)
            {
                cumulative.AddRange([$"PAdES_-_PAdES-{level}{algorithm}", $"ASiC-E_XAdES-1_XAdES-{level}{algorithm}"]);
            }

            foreach (var name in cumulative)
            {
                yield return name;
                yield return name + "+ДСТУ";
                yield return name + "+ГОСТ";
            }
        }
    }

    /// <summary>
    /// The level a sample was signed at, as its name tells it.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The level.</returns>
    private static string LevelOf(string name)
    {
        var level = Path.GetFileNameWithoutExtension(name).Split('+')[0].Split('_')[2];
        return level switch
        {
            "CAdES-XLong-CSK" => "XL-CSK",
            "CAdES-XLong" => "XL",
            _ => level[(level.IndexOf('-', StringComparison.Ordinal) + 1)..],
        };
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
    private static string Fixtures() => Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "Modules", "ODC.Modules.Documents.UnitTests", "Fixtures");

    /// <summary>
    /// The signer's certificate a signature file carries: the first certificate with a taxpayer number in a CMS
    /// signature, an XML signature, a PDF's signature dictionaries or the entries of a container.
    /// </summary>
    /// <param name="file">The signature file.</param>
    /// <returns>The certificate, or <see langword="null"/>.</returns>
    private static X509Certificate2? SignerOf(byte[] file)
        => CertificatesIn(file, 0).FirstOrDefault(static c => DocumentSignatureVerifier.TaxNumberOf(c) is not null);

    /// <summary>
    /// The times the signature time-stamps of the national algorithms in a CMS file state (none for another file).
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The times.</returns>
    private static List<DateTimeOffset> StampTimes(byte[] file)
    {
        if (Cms(file) is not { } cms)
        {
            return [];
        }

        return cms.SignerInfos.Cast<SignerInfo>()
            .SelectMany(static signer => signer.UnsignedAttributes.Cast<CryptographicAttributeObject>())
            .Where(static attribute => attribute.Oid.Value == "1.2.840.113549.1.9.16.2.14")
            .SelectMany(static attribute => attribute.Values.Cast<AsnEncodedData>())
            .Where(static value => TimeStampTokens.IsNational(value.RawData) == true)
            .Select(static value => TimeStampTokens.TimeOf(value.RawData))
            .OfType<DateTimeOffset>()
            .ToList();
    }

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

        if (XadesDocument.Load(file, new XadesBudget(XadesLimits.Default, file.Length)) is { } xml)
        {
            return xml.Xml.GetElementsByTagName("*").OfType<System.Xml.XmlElement>()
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
    /// The settings of a check: no revocation check and no download (a sample is checked at the moment it was signed, whenever
    /// the test runs).
    /// </summary>
    /// <returns>The options.</returns>
    private static IOptions<SigningOptions> Settings()
        => Options.Create(new SigningOptions { CheckRevocation = false, Iit = new IitOptions { StorePath = "iit" }, TrustList = { CacheFolder = "cache", RefreshInterval = TimeSpan.Zero } });

    /// <summary>
    /// The bundled trust list in the test folder.
    /// </summary>
    /// <returns>The store.</returns>
    private TrustListStore Store() => new(new WebEnvironment(_folder.Path), Settings(), new RecordingLogger<TrustListStore>());

    /// <summary>
    /// The IIT library on the test folder with a trust list.
    /// </summary>
    /// <param name="store">The trust list.</param>
    /// <returns>The verifier.</returns>
    private IitSignatureVerifier Library(TrustListStore store) => new(store, Settings(), new WebEnvironment(_folder.Path), _libraryLog);

    /// <summary>
    /// The trust of the bundled list, as the server's, without asking the authorities for a status: the signatures of the
    /// long-term levels carry the authorities' own certificates, which only the list tells from forged ones (audit SIG-04).
    /// </summary>
    /// <param name="list">The trust list.</param>
    private sealed class BundledTrust(TrustList list) : ICertificateTrust
    {
        /// <inheritdoc />
        public Task<CertificateTrustResult> CheckAsync(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at, CancellationToken cancellationToken)
            => Task.FromResult(CertificateChains.Check(certificate, extra, ListedCertificates.Of(list).Authorities, at).Result);

        /// <inheritdoc />
        public bool MayBeCarried(X509Certificate2 certificate) => ListedCertificates.Of(list).MayBeCarried(certificate);

        /// <inheritdoc />
        public bool IsListed(X509Certificate2 certificate) => ListedCertificates.Of(list).Contains(certificate);

        /// <inheritdoc />
        public X509Certificate2Collection AllListed() => ListedCertificates.Of(list).All;
    }

    /// <summary>
    /// What a sample signs, read from its name (<see cref="Matrix"/>): <c>sample.pdf</c> for PAdES, <c>sample.xml</c>
    /// for enveloped XAdES, <c>sample.txt</c> with <c>sample-2.txt</c> for ASiC-E and XAdES of two files,
    /// <c>sample.txt</c> otherwise; an appended one (<c>+ДСТУ</c>, <c>+ГОСТ</c>) continues the sample named without
    /// that ending.
    /// </summary>
    /// <param name="Format">The format.</param>
    /// <param name="Files">The signed files with their names.</param>
    /// <param name="Previous">The version the signature was appended to, if any.</param>
    private sealed record Sample(SignatureFormat Format, IReadOnlyList<(string Name, byte[] Data)> Files, byte[]? Previous)
    {
        /// <summary>
        /// Reads what a sample signs from its name.
        /// </summary>
        /// <param name="name">The file name.</param>
        /// <returns>The sample.</returns>
        public static Sample Read(string name)
        {
            var stem = Path.GetFileNameWithoutExtension(name);
            var appended = stem.EndsWith("+ДСТУ", StringComparison.Ordinal) || stem.EndsWith("+ГОСТ", StringComparison.Ordinal);
            var first = appended ? stem[..^"+ДСТУ".Length] : stem;
            var parts = first.Split('_');
            var format = parts[0] switch
            {
                "CAdES" => SignatureFormat.CAdES,
                "XAdES" => SignatureFormat.XAdES,
                "PAdES" => SignatureFormat.PAdES,
                "ASiC-S" => SignatureFormat.AsicS,
                "ASiC-E" => SignatureFormat.AsicE,
                _ => throw new InvalidOperationException($"{name}: the name does not begin with a format of docs/signing-samples.md."),
            };
            string[] files = (format, parts[1]) switch
            {
                (SignatureFormat.PAdES, _) => ["sample.pdf"],
                (SignatureFormat.XAdES, "enveloped") => ["sample.xml"],
                (SignatureFormat.XAdES, "detached-2") or (SignatureFormat.AsicE, "CAdES" or "XAdES") => ["sample.txt", "sample-2.txt"],
                _ => ["sample.txt"],
            };
            var previous = appended ? File.ReadAllBytes(Path.Combine(SignedFolder(), first + Path.GetExtension(name))) : null;
            return new Sample(format, [.. files.Select(static f => (f, File.ReadAllBytes(Path.Combine(Fixtures(), f))))], previous);
        }

        /// <summary>
        /// The same files with the last one changed (and the previous version of an appended one).
        /// </summary>
        /// <returns>The sample.</returns>
        public Sample Changed() => this with { Files = [.. Files.SkipLast(1), (Files[^1].Name, [.. Files[^1].Data, (byte)'!'])], Previous = Previous is null ? null : [.. Previous, (byte)'!'] };

        /// <summary>
        /// What the server checks the signature against: the files, the previous version of an appended one, any time
        /// since the trust list's CAs began, the account's number.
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
                Previous is null ? default(ReadOnlyMemory<byte>?) : Previous,
                new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
                now.AddDays(1),
                now,
                taxNumber,
                Files: Files.Count > 1 ? [.. Files.Select(static f => (ReadOnlyMemory<byte>)f.Data)] : null,
                FileNames: [.. Files.Select(static f => f.Name)]);
        }
    }
}
