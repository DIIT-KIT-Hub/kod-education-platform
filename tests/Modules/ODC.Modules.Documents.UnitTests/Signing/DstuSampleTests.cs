using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// A real signature of the national algorithms (ДСТУ 4145) verified the whole way the server verifies a document's
/// signature: <see cref="DocumentSignatureVerifier"/> reads the CMS, checks the certificate (qualified, for signing,
/// carrying the taxpayer number the account would have, in force at the signing time) and hands the signature to the
/// IIT library on the server (<see cref="IitSignatureVerifier"/>) with the bundled trust list (review C1, R3-N02). Such a
/// signature needs a qualified key, so the sample is made once by a person and kept in <c>Fixtures</c>: the document
/// <c>dstu-sample.txt</c> and its detached CAdES signature <c>dstu-sample.txt.p7s</c>. The repository keeps the signature
/// only in the encrypted archive of the samples (<c>docs/signing-samples.md</c>), which the build server opens with the
/// repository secret: then the test must run. Until the signature is there the test is skipped with the reason; making
/// it is described in <c>src/ODC.Web/Native/iit/README.md</c>.
/// </summary>
[Collection(IitLibraryCollection.Name)]
public sealed class DstuSampleTests : IDisposable
{
    /// <summary>
    /// The content root (the trust list copy, the library's store).
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// An authority the sample has nothing to do with: the trust of SHA-2 certificates and stamps is not under test.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="DstuSampleTests"/> class with the bundled trust list.
    /// </summary>
    public DstuSampleTests()
    {
        var bundled = Directory.CreateDirectory(Path.Combine(_folder.Path, "wwwroot", "lib", "eusign", "data")).FullName;
        foreach (var name in new[] { "CAs.json", "CACertificates.p7b" })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "TrustList", name), Path.Combine(bundled, name));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _authority.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task A_real_signature_of_the_national_algorithms_is_verified_as_its_signers()
    {
        // Skipped until a person made the sample (it cannot be made without a qualified key); the build server has it from
        // the repository's encrypted archive when it holds the key, and then the test must run.
        if (DstuSample.Load() is not { } sample)
        {
            Required.SkipWithoutSigningSamples("dstu", DstuSample.MissingReason);
            return;
        }

        var cms = new SignedCms(new ContentInfo(sample.Document), detached: true);
        cms.Decode(sample.Signature);
        var signer = Assert.Single(cms.SignerInfos.Cast<SignerInfo>());
        var certificate = signer.Certificate ?? throw new InvalidOperationException("The sample carries no signer's certificate.");
        var taxNumber = DocumentSignatureVerifier.TaxNumberOf(certificate);
        Assert.NotNull(taxNumber);
        var signedAt = signer.SignedAttributes.OfType<CryptographicAttributeObject>()
            .SelectMany(static a => a.Values.OfType<Pkcs9SigningTime>())
            .Select(static t => new DateTimeOffset(t.SigningTime, TimeSpan.Zero))
            .FirstOrDefault(new DateTimeOffset(certificate.NotBefore.ToUniversalTime().AddMinutes(1)));

        var library = Library();
        var (_, ready, detail) = await library.StateAsync(TestContext.Current.CancellationToken);
        Assert.True(ready, detail);
        var verifier = new DocumentSignatureVerifier(_authority.Trust, library, new PdfInspection(PdfLimits.Default), new XadesInspection(XadesLimits.Default));

        var verified = verifier.Verify(Evidence(sample, signedAt, taxNumber));
        Assert.True(verified.IsSuccess, $"{verified.Error?.Code}: {verified.Error?.Message}");
        Assert.Equal(SignatureCheck.Server, verified.Value.Check);
        Assert.Equal(certificate.SerialNumber, verified.Value.Certificate.SerialNumber, StringComparer.OrdinalIgnoreCase);

        // The same signature is refused for other bytes and for an account with another taxpayer number.
        var changed = sample with { Document = [.. sample.Document, (byte)'!'] };
        Assert.False(verifier.Verify(Evidence(changed, signedAt, taxNumber)).IsSuccess);
        Assert.Equal("certificate_other_person", verifier.Verify(Evidence(sample, signedAt, taxNumber == "1234567899" ? "3000011113" : "1234567899")).Error?.Code);
    }

    /// <summary>
    /// What the server checks the sample against: the document, the time around the signing and the account's number.
    /// </summary>
    /// <param name="sample">The sample.</param>
    /// <param name="signedAt">When it was signed.</param>
    /// <param name="taxNumber">The taxpayer number of the account.</param>
    /// <returns>The evidence.</returns>
    private static SignatureEvidence Evidence(DstuSample sample, DateTimeOffset signedAt, string taxNumber)
        => new(SignatureFormat.CAdES, sample.Document, sample.Signature, null, signedAt.AddDays(-1), signedAt.AddDays(1), signedAt, taxNumber);

    /// <summary>
    /// The IIT library on the test folder with the bundled trust list, no revocation check and no download (the sample
    /// is checked at the moment it was signed, whenever the test runs).
    /// </summary>
    /// <returns>The verifier.</returns>
    private IitSignatureVerifier Library()
    {
        var options = Options.Create(new SigningOptions { CheckRevocation = false, Iit = new IitOptions { StorePath = "iit" }, TrustList = { CacheFolder = "cache", RefreshInterval = TimeSpan.Zero } });
        var environment = new WebEnvironment(_folder.Path);
        return new IitSignatureVerifier(new TrustListStore(environment, options, new RecordingLogger<TrustListStore>()), options, environment, new RecordingLogger<IitSignatureVerifier>());
    }

    /// <summary>
    /// The sample: a document and its detached CAdES signature of the national algorithms, made once with a qualified key.
    /// </summary>
    /// <param name="Document">The signed document.</param>
    /// <param name="Signature">The signature file.</param>
    private sealed record DstuSample(byte[] Document, byte[] Signature)
    {
        /// <summary>
        /// Why the test is skipped without the sample.
        /// </summary>
        public const string MissingReason = "No ДСТУ sample: sign tests/Modules/ODC.Modules.Documents.UnitTests/Fixtures/dstu-sample.txt (or any document saved there as dstu-sample.<extension>) once with a qualified key (CAdES, detached) and save the signature beside it with .p7s added (src/ODC.Web/Native/iit/README.md).";

        /// <summary>
        /// Reads the sample, or nothing while no signature is there: the first <c>dstu-sample.*.p7s</c> of the fixtures
        /// whose document (its name without <c>.p7s</c>) is beside it. The fixtures folder keeps only the plain text sample
        /// in git: a real signature names its signer and their taxpayer number, so it stays on the machine that made it.
        /// </summary>
        /// <returns>The sample, or <see langword="null"/>.</returns>
        public static DstuSample? Load()
        {
            var folder = Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "Modules", "ODC.Modules.Documents.UnitTests", "Fixtures");
            var signature = Directory.EnumerateFiles(folder, "dstu-sample.*.p7s")
                .Order(StringComparer.Ordinal)
                .FirstOrDefault(static file => File.Exists(file[..^".p7s".Length]));
            return signature is null ? null : new DstuSample(File.ReadAllBytes(signature[..^".p7s".Length]), File.ReadAllBytes(signature));
        }
    }
}
