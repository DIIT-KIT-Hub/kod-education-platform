using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

public sealed class TrustListTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Bundled_trust_list_is_valid_and_lists_provider_servers()
    {
        var valid = TrustList.TryCreate(Bundled("CAs.json"), Bundled("CACertificates.p7b"), Now, out var list, out var error);

        Assert.True(valid, error);
        Assert.True(list!.ProviderCount >= 30);
        Assert.True(list.CertificateCount >= 500);
        Assert.True(list.ContainsHost("acsk.privatbank.ua"));
        Assert.True(list.ContainsHost("ca.diia.gov.ua"));
        Assert.True(list.ContainsHost("CA.MONOBANK.UA"));
        Assert.NotEqual(list.ProvidersETag, list.CertificatesETag);
    }

    [Fact]
    public void Every_time_stamping_service_of_the_bundled_list_is_recognised()
    {
        // Review R3-C01: 23 services in force (monobank, ПРАВЕКС БАНК, СЕНС БАНК and others) name a second usage or leave the
        // extension uncritical, and the valid signatures of their clients were refused.
        Assert.True(TrustList.TryCreate(Bundled("CAs.json"), Bundled("CACertificates.p7b"), Now, out var list, out var error), error);
        var listed = ListedCertificates.Of(list!);
        byte[] timeStamping = [0x06, 0x08, 0x2B, 0x06, 0x01, 0x05, 0x05, 0x07, 0x03, 0x08];
        var services = listed.All
            .Where(static c => c.NotBefore.ToUniversalTime() <= Now.UtcDateTime && c.NotAfter.ToUniversalTime() >= Now.UtcDateTime)
            .Where(c => c.Extensions["2.5.29.37"] is { } usages && usages.RawData.AsSpan().IndexOf(timeStamping) >= 0)
            .ToList();

        Assert.True(services.Count > 100, $"{services.Count} services");
        Assert.Contains(services, static c => !c.Extensions["2.5.29.37"]!.Critical);
        Assert.Contains(services, static c => c.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single().EnhancedKeyUsages.Count > 1);
        Assert.All(services, c => Assert.True(TimeStampTokens.IsTimeStamping(c) && TimeStampTokens.MayStamp(c, listed.Contains(c)), c.Subject));
    }

    [Fact]
    public void Truncated_or_substituted_files_are_rejected()
    {
        var certificates = Bundled("CACertificates.p7b");

        Assert.False(TrustList.TryCreate(Encoding.UTF8.GetBytes("<html>error</html>"), certificates, Now, out _, out _));
        Assert.False(TrustList.TryCreate(Encoding.UTF8.GetBytes("""[{"issuerCNs":["A"]}]"""), certificates, Now, out _, out var tooFew));
        Assert.Contains("Too few", tooFew, StringComparison.Ordinal);
        Assert.False(TrustList.TryCreate(Bundled("CAs.json"), certificates[..100], Now, out _, out _));
    }

    [Fact]
    public void A_signed_certificate_bundle_is_not_the_publishers_and_is_refused()
    {
        // The publisher's bundle carries certificates only. A signature over it, valid or not, proves nothing about who
        // published it (anyone can sign with a certificate of their own), so the list never claims to have checked one
        // (review L14): such a bundle is refused, and what vouches for a list is the channel and the operator's approval.
        var published = new SignedCms();
        published.Decode(Bundled("CACertificates.p7b"));
        Assert.Empty(published.SignerInfos);

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Someone, O=Not the publisher", key, HashAlgorithmName.SHA256);
        using var signer = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var resigned = new SignedCms(new ContentInfo([1, 2, 3]));
        resigned.ComputeSignature(new CmsSigner(signer));
        foreach (var certificate in published.Certificates.Take(20))
        {
            resigned.AddCertificate(certificate);
        }

        Assert.False(TrustList.TryCreate(Bundled("CAs.json"), resigned.Encode(), Now, out _, out var error));
        Assert.Contains("carries a signature", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ca.edin.ua/services/ocsp/", "ca.edin.ua")]
    [InlineData("http://acsk.privatbank.ua/services/tsp/", "acsk.privatbank.ua")]
    [InlineData("CA.Tax.Gov.UA:80", "ca.tax.gov.ua")]
    [InlineData("", null)]
    [InlineData("bad host/x", null)]
    public void Hosts_are_extracted_from_addresses(string address, string? expected)
        => Assert.Equal(expected, TrustList.HostOf(address));

    private static byte[] Bundled(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TrustList", name));
}
