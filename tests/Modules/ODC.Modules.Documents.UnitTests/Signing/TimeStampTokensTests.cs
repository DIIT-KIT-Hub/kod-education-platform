using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Signing.Services;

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

    [Fact]
    public void A_token_without_the_certificate_of_its_service_is_verified_with_the_listed_one_r3_d02()
    {
        // Review R3-D02: the provider's library does not ask the service for its certificate, so the token carries none.
        using var service = TimeStamps.Service(_authority, Now, critical: false);
        using var another = TimeStamps.Service(_authority, Now, critical: false);
        var whole = TimeStamps.Token(Data, service, Now);
        var bare = TimeStamps.WithoutCertificates(whole);
        X509Certificate2Collection listed = [_authority.Root, another, service];

        Assert.False(TimeStampTokens.IsBare(whole));
        Assert.True(TimeStampTokens.IsBare(bare));
        Assert.False(TimeStampTokens.IsBare([1, 2, 3]));

        // Without the trust list nobody knows who signed it; with it, the listed certificate the token names did.
        Assert.Null(TimeStampTokens.Verify(bare, Data));
        var stamp = TimeStampTokens.Verify(bare, Data, listed);
        Assert.NotNull(stamp);
        Assert.Equal(Now.ToUnixTimeSeconds(), stamp.At.ToUnixTimeSeconds());
        Assert.Equal(service.Thumbprint, stamp.Authority.Thumbprint);
        Assert.NotNull(TimeStampTokens.Verify(bare, null, listed));
        Assert.NotNull(TimeStampTokens.VerifyImprint(bare, "2.16.840.1.101.3.4.2.1", SHA256.HashData(Data), listed));
        Assert.True(TimeStampTokens.IsOfListedService(bare, listed));

        // A list without that very certificate has no service of the token, whatever else it holds.
        Assert.Null(TimeStampTokens.Verify(bare, Data, [_authority.Root, another]));
        Assert.False(TimeStampTokens.IsOfListedService(bare, [_authority.Root, another]));
        Assert.Null(TimeStampTokens.Verify(bare, Data, []));
    }

    [Fact]
    public void A_token_without_a_certificate_is_held_to_every_rule_of_one_that_carries_it_r3_d02()
    {
        using var service = TimeStamps.Service(_authority, Now, critical: false);
        using var another = TimeStamps.Service(_authority, Now, critical: false);
        X509Certificate2Collection listed = [_authority.Root, another, service];
        var bare = TimeStamps.WithoutCertificates(TimeStamps.Token(Data, service, Now));
        var changed = (byte[])bare.Clone();
        changed[^1] ^= 1;

        // Other bytes, another digest, a changed signature.
        Assert.Null(TimeStampTokens.Verify(bare, [1, 2, 3], listed));
        Assert.Null(TimeStampTokens.VerifyImprint(bare, "2.16.840.1.101.3.4.2.1", SHA256.HashData([1, 2, 3]), listed));
        Assert.Null(TimeStampTokens.Verify(changed, Data, listed));
        Assert.Null(TimeStampTokens.Verify(changed, null, listed));

        // The signed attributes name another listed certificate than the signer identifier, or none: the key of neither
        // is tried.
        var misnamed = TimeStamps.WithoutCertificates(TimeStamps.Token(Data, service, Now, Naming(TimeStamps.SigningCertificate(another))));
        var unnamed = TimeStamps.WithoutCertificates(TimeStamps.Token(Data, service, Now, new AsnEncodedData("1.2.840.113549.1.9.16.2.99", [0x05, 0x00])));
        Assert.Null(TimeStampTokens.Verify(misnamed, Data, listed));
        Assert.False(TimeStampTokens.IsOfListedService(misnamed, listed));
        Assert.Null(TimeStampTokens.Verify(unnamed, Data, listed));

        // The listed certificate was not in force at the time the token states.
        Assert.Null(TimeStampTokens.Verify(TimeStamps.WithoutCertificates(TimeStamps.Token(Data, service, Now.AddYears(2))), Data, listed));

        // A certificate the token carries is the one judged, never a listed one in its place.
        using var stranger = new TestAuthority("Чужий ЦСК");
        using var foreign = TimeStamps.Service(stranger, Now);
        var carried = TimeStampTokens.Verify(TimeStamps.Token(Data, foreign, Now), Data, listed);
        Assert.NotNull(carried);
        Assert.Equal(foreign.Thumbprint, carried.Authority.Thumbprint);
    }

    /// <summary>
    /// A signing-certificate-v2 attribute.
    /// </summary>
    /// <param name="value">Its value.</param>
    /// <returns>The attribute.</returns>
    private static AsnEncodedData Naming(byte[] value) => new("1.2.840.113549.1.9.16.2.47", value);
}
