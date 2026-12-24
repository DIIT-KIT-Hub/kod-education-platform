using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Documents.UnitTests.Support;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The server's own verification of RFC 3161 time-stamp tokens (review R3-C01): everything .NET checks but the criticality of the
/// authority's extended key usage, which the trust list decides.
/// </summary>
public sealed class TimeStampTokensTests : IDisposable
{
    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    /// <summary>
    /// The bytes that are stamped.
    /// </summary>
    private static readonly byte[] Data = Encoding.UTF8.GetBytes("Значення підпису");

    /// <summary>
    /// The certification authority of the tests.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <inheritdoc />
    public void Dispose() => _authority.Dispose();

    [Theory]
    [InlineData(true, TimeStamps.TimeStamping)]
    [InlineData(false, TimeStamps.TimeStamping)]
    [InlineData(true, TimeStamps.OcspSigning, TimeStamps.TimeStamping)]
    [InlineData(false, TimeStamps.TimeStamping, TimeStamps.OcspSigning)]
    public void A_token_is_verified_whatever_the_form_of_its_authoritys_usage(bool critical, params string[] usages)
    {
        using var service = TimeStamps.Service(_authority, Now, critical, usages);

        var stamp = TimeStampTokens.Verify(TimeStamps.Token(Data, service, Now), Data);

        Assert.NotNull(stamp);
        Assert.Equal(Now.ToUnixTimeSeconds(), stamp.At.ToUnixTimeSeconds());
        Assert.Equal(service.Thumbprint, stamp.Authority.Thumbprint);
        Assert.True(TimeStampTokens.IsTimeStamping(service));

        // The trust list's own certificate may stamp however its usage is written, one it does not hold only by RFC 3161.
        Assert.True(TimeStampTokens.MayStamp(service, listed: true));
        Assert.Equal(critical, TimeStampTokens.MayStamp(service, listed: false));
    }

    [Fact]
    public void A_certificate_without_the_time_stamping_usage_never_stamps()
    {
        using var other = TimeStamps.Service(_authority, Now, critical: true, TimeStamps.OcspSigning);
        using var person = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));

        foreach (var certificate in new[] { other, person, _authority.Root })
        {
            Assert.False(TimeStampTokens.IsTimeStamping(certificate));
            Assert.False(TimeStampTokens.MayStamp(certificate, listed: true));
        }
    }

    [Fact]
    public void A_token_of_other_bytes_changed_or_naming_another_certificate_is_no_time_stamp()
    {
        using var service = TimeStamps.Service(_authority, Now, critical: false);
        using var another = TimeStamps.Service(_authority, Now, critical: false);
        var token = TimeStamps.Token(Data, service, Now);
        var changed = (byte[])token.Clone();
        changed[^1] ^= 1;

        Assert.NotNull(TimeStampTokens.Verify(token, Data));
        Assert.NotNull(TimeStampTokens.Verify(token, null));
        Assert.Null(TimeStampTokens.Verify(token, [1, 2, 3]));
        Assert.Null(TimeStampTokens.Verify(changed, Data));
        Assert.Null(TimeStampTokens.Verify(changed, null));
        Assert.Null(TimeStampTokens.Verify([1, 2, 3], Data));

        // The signed attributes name another certificate or none, or the authority was not in force then.
        Assert.Null(TimeStampTokens.Verify(TimeStamps.Token(Data, service, Now, Naming(TimeStamps.SigningCertificate(another))), Data));
        Assert.Null(TimeStampTokens.Verify(TimeStamps.Token(Data, service, Now, new AsnEncodedData("1.2.840.113549.1.9.16.2.99", [0x05, 0x00])), Data));
        Assert.Null(TimeStampTokens.Verify(TimeStamps.Token(Data, service, Now.AddYears(2)), Data));
    }

    [Fact]
    public void The_first_signing_certificate_attribute_names_the_authority_too()
    {
        using var service = TimeStamps.Service(_authority, Now);
        using var another = TimeStamps.Service(_authority, Now);
        static AsnEncodedData First(X509Certificate2 certificate) => new("1.2.840.113549.1.9.16.2.12", TimeStamps.SigningCertificate(certificate.GetCertHash()));

        Assert.NotNull(TimeStampTokens.Verify(TimeStamps.Token(Data, service, Now, First(service)), Data));
        Assert.Null(TimeStampTokens.Verify(TimeStamps.Token(Data, service, Now, First(another)), Data));

        // SHA-1 belongs to the first attribute only.
        Assert.Null(TimeStampTokens.Verify(TimeStamps.Token(Data, service, Now, Naming(TimeStamps.SigningCertificate(service.GetCertHash(), "1.3.14.3.2.26"))), Data));
    }

    /// <summary>
    /// A signing-certificate-v2 attribute.
    /// </summary>
    /// <param name="value">Its value.</param>
    /// <returns>The attribute.</returns>
    private static AsnEncodedData Naming(byte[] value) => new("1.2.840.113549.1.9.16.2.47", value);
}
