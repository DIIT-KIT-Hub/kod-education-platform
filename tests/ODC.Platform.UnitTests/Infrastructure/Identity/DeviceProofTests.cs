using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;

namespace ODC.Platform.UnitTests.Infrastructure.Identity;

/// <summary>
/// The proofs, the challenges and the headers of a sign-in bound to its device (W3C Device Bound Session Credentials): what
/// is read, and everything that is refused before a key is trusted.
/// </summary>
public sealed class DeviceProofTests
{
    /// <summary>
    /// A challenge.
    /// </summary>
    private const string Challenge = "a-challenge";

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 24, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The Data Protection keys.
    /// </summary>
    private readonly EphemeralDataProtectionProvider _keys = new();

    /// <summary>
    /// Gets the challenges under test.
    /// </summary>
    private DeviceChallenges Challenges => new(_keys, Options.Create(new DeviceBindingOptions()), _clock);

    [Theory]
    [InlineData(0, DeviceKeyAlgorithm.Es256)]
    [InlineData(2048, DeviceKeyAlgorithm.Rs256)]
    [InlineData(4096, DeviceKeyAlgorithm.Rs256)]
    public void A_registration_brings_the_key_it_is_signed_with(int rsaBits, DeviceKeyAlgorithm algorithm)
    {
        using var device = rsaBits == 0 ? new SoftwareDevice() : new SoftwareDevice(rsaBits);

        var proof = DeviceProof.Read(device.Prove(Challenge, withKey: true));

        Assert.NotNull(proof);
        Assert.Equal((algorithm, Challenge), (proof.Algorithm, proof.Challenge));
        Assert.Equal(device.PublicKey, proof.Key?.SubjectPublicKeyInfo);
        Assert.InRange(device.PublicKey.Length, 1, DeviceKey.MaxLength);
        Assert.True(proof.IsSignedBy(proof.Key!));
    }

    [Theory]
    [InlineData("jwk")]
    [InlineData("key")]
    public void The_key_is_found_in_the_payload_too(string member)
    {
        using var device = new SoftwareDevice();

        var proof = DeviceProof.Read(device.Prove(Challenge, withKey: false, (_, payload) => payload[member] = device.Jwk()));

        Assert.Equal(device.PublicKey, proof?.Key?.SubjectPublicKeyInfo);
    }

    [Fact]
    public void A_renewal_brings_no_key_and_is_checked_with_the_stored_one()
    {
        using var device = new SoftwareDevice();
        using var other = new SoftwareDevice();
        using var rsa = new SoftwareDevice(2048);

        var proof = DeviceProof.Read(device.Prove(Challenge, withKey: false));

        Assert.NotNull(proof);
        Assert.Null(proof.Key);
        Assert.True(proof.IsSignedBy(new DeviceKey(DeviceKeyAlgorithm.Es256, device.PublicKey)));
        Assert.False(proof.IsSignedBy(new DeviceKey(DeviceKeyAlgorithm.Es256, other.PublicKey)));

        // The algorithm is the stored key's, whatever the proof names.
        Assert.False(proof.IsSignedBy(new DeviceKey(DeviceKeyAlgorithm.Rs256, rsa.PublicKey)));
        var renamed = DeviceProof.Read(device.Prove(Challenge, withKey: false, static (header, _) => header["alg"] = "RS256"));
        Assert.False(renamed!.IsSignedBy(new DeviceKey(DeviceKeyAlgorithm.Es256, device.PublicKey)));
    }

    [Theory]
    [InlineData("alg", "none")]
    [InlineData("alg", "HS256")]
    [InlineData("alg", "ES384")]
    [InlineData("alg", "es256")]
    [InlineData("alg", "RS256")]
    [InlineData("typ", "JWT")]
    [InlineData("typ", "at+jwt")]
    [InlineData("typ", null)]
    [InlineData("crit", "b64")]
    public void A_header_of_anything_else_is_refused(string name, string? value)
    {
        using var device = new SoftwareDevice();

        Assert.Null(DeviceProof.Read(device.Prove(Challenge, withKey: true, (header, _) => header[name] = value)));
    }

    [Fact]
    public void A_key_the_cabinet_did_not_ask_for_is_refused()
    {
        using var weak = new SoftwareDevice(1024);
        using var curve = new SoftwareDevice(ECCurve.NamedCurves.nistP384);
        using var device = new SoftwareDevice();
        using var rsa = new SoftwareDevice(2048);

        Assert.Null(DeviceProof.Read(weak.Prove(Challenge, withKey: true)));
        Assert.Null(DeviceProof.Read(curve.Prove(Challenge, withKey: true)));
        Assert.Null(DeviceProof.Read(rsa.Prove(Challenge, withKey: true, static (header, _) => header["jwk"]!["e"] = "Aw")));

        // A private member, a point that is not on the curve, a key that is no object.
        Assert.Null(DeviceProof.Read(device.Prove(Challenge, withKey: true, static (header, _) => header["jwk"]!["d"] = "AQ")));
        Assert.Null(DeviceProof.Read(device.Prove(Challenge, withKey: true, static (header, _) => header["jwk"]!["y"] = Base64Url.EncodeToString(new byte[32]))));
        Assert.Null(DeviceProof.Read(device.Prove(Challenge, withKey: true, static (header, _) => header["jwk"] = "key")));
    }

    [Fact]
    public void A_signature_over_something_else_or_in_der_proves_nothing()
    {
        using var device = new SoftwareDevice();
        using var der = new SoftwareDevice { SignsInDer = true };
        var parts = device.Prove(Challenge, withKey: true).Split('.');
        var changed = SoftwareDevice.Part(new JsonObject { ["jti"] = "another" });

        var tampered = DeviceProof.Read($"{parts[0]}.{changed}.{parts[2]}");
        Assert.False(tampered!.IsSignedBy(tampered.Key!));
        var inDer = DeviceProof.Read(der.Prove(Challenge, withKey: true));
        Assert.False(inDer!.IsSignedBy(inDer.Key!));
    }

    [Fact]
    public void What_is_no_compact_jws_of_a_reasonable_size_is_refused()
    {
        using var device = new SoftwareDevice();
        var good = device.Prove(Challenge, withKey: true);
        var parts = good.Split('.');
        var twice = Base64Url.EncodeToString(Encoding.UTF8.GetBytes("""{"jti":"a","jti":"b"}"""));

        Assert.NotNull(DeviceProof.Read(good));
        Assert.All(
            new[]
            {
                null,
                string.Empty,
                "..",
                $"{parts[0]}.{parts[1]}",
                $"{parts[0]}.{parts[1]}.",
                good + ".x",
                good + "=",
                $"{parts[0]} .{parts[1]}.{parts[2]}",
                device.Sign($"{parts[0]}.{twice}"),
                device.Sign($"{parts[0]}.{SoftwareDevice.Part(new JsonArray())}"),
                device.Prove(Challenge, withKey: true, static (_, payload) => payload.Remove("jti")),
                device.Prove(new string('a', DeviceProof.MaxLength), withKey: true),
            },
            static value => Assert.Null(DeviceProof.Read(value)));
    }

    [Theory]
    [InlineData("""{"jti":"\ud800"}""")]
    [InlineData("""{"jti":"a-challenge","aud":"\ud800"}""")]
    [InlineData("""{"jti":"a-challenge","jwk":{"kty":"\ud800"}}""")]
    [InlineData("""{"jti":"a-challenge","jwk":{"kty":"EC","crv":"P-256","x":"\udfff"}}""")]
    public void Review13_R1_a_text_that_is_no_unicode_is_no_proof(string payload)
    {
        // R1-D05: an escape of a lone surrogate is valid JSON to the parser and threw when it was read as a text (500).
        using var device = new SoftwareDevice();
        var header = SoftwareDevice.Part(new JsonObject { ["typ"] = "dbsc+jwt", ["alg"] = "ES256" });

        Assert.Null(DeviceProof.Read(device.Sign($"{header}.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payload))}")));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("the cabinet", true)]
    [InlineData("https://odc.test/api/v1/auth/session/binding", true)]
    [InlineData("https://ODC.TEST", true)]
    [InlineData("https://elsewhere.test/", false)]
    public void A_proof_for_another_site_is_not_meant_for_this_one(string? audience, bool meant)
    {
        using var device = new SoftwareDevice();

        var proof = DeviceProof.Read(device.Prove(Challenge, withKey: true, (_, payload) => payload["aud"] = audience));

        Assert.Equal(meant, proof!.IsMeantFor("odc.test"));
    }

    [Theory]
    [InlineData(DeviceChallengeKind.Registration)]
    [InlineData(DeviceChallengeKind.Refresh)]
    public void A_challenge_says_what_it_is_for_until_it_is_over(DeviceChallengeKind kind)
    {
        var family = Guid.CreateVersion7();
        var challenge = Challenges.Issue(kind, family, 7);

        Assert.Equal(new DeviceChallenge(kind, family, 7), Challenges.Read(challenge));
        Assert.NotEqual(challenge, Challenges.Issue(kind, family, 7));
        _clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        Assert.NotNull(Challenges.Read(challenge));
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(Challenges.Read(challenge));
    }

    [Fact]
    public void A_challenge_nobody_here_issued_is_none()
    {
        var foreign = new DeviceChallenges(new EphemeralDataProtectionProvider(), Options.Create(new DeviceBindingOptions()), _clock);

        Assert.Null(Challenges.Read(foreign.Issue(DeviceChallengeKind.Refresh, Guid.CreateVersion7(), 1)));
        Assert.Null(Challenges.Read("made-up"));
        Assert.Null(Challenges.Read("not base64url!"));
        Assert.Null(Challenges.Read(string.Empty));
    }

    [Theory]
    [InlineData("\"abc.def\"", "abc.def")]
    [InlineData("  \"abc\" ", "abc")]
    [InlineData("\"a\\\"b\\\\c\"", "a\"b\\c")]
    [InlineData("abc.d-e_f", "abc.d-e_f")]
    [InlineData("\"\"", "")]
    [InlineData("", null)]
    [InlineData("\"abc", null)]
    [InlineData("\"abc\\\"", null)]
    [InlineData("\"a\\b\"", null)]
    [InlineData("\"abc\";id=\"x\"", null)]
    [InlineData("\"abc\", \"def\"", null)]
    [InlineData("abc, def", null)]
    [InlineData("abc;id=x", null)]
    [InlineData("a\tb", null)]
    [InlineData("\"ключ\"", null)]
    public void A_header_is_read_as_one_string(string header, string? expected)
        => Assert.Equal(expected, DeviceHeaders.ReadString(header));

    [Fact]
    public void A_header_sent_twice_or_not_at_all_is_none()
    {
        Assert.Null(DeviceHeaders.ReadString(StringValues.Empty));
        Assert.Null(DeviceHeaders.ReadString(new StringValues(["\"a\"", "\"b\""])));
    }

    [Fact]
    public void The_answers_name_the_algorithms_the_address_and_the_session()
    {
        var response = new DefaultHttpContext().Response;
        var family = Guid.Parse("0193f6a0-0000-7000-8000-000000000001");

        DeviceHeaders.WriteRegistration(response, "one");
        DeviceHeaders.WriteChallenge(response, "two", family);

        Assert.Equal("(ES256 RS256);path=\"/api/v1/auth/session/binding\";challenge=\"one\"", response.Headers[DeviceHeaders.Registration].ToString());
        Assert.Equal("\"two\";id=\"0193f6a0-0000-7000-8000-000000000001\"", response.Headers[DeviceHeaders.Challenge].ToString());
    }
}
