using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ODC.Modules.Notifications.Push.Options;
using ODC.Modules.Notifications.Push.Services;

namespace ODC.Modules.Notifications.UnitTests.Push;

/// <summary>
/// The cryptography of Web Push against its standards, and which addresses and keys of a browser are taken.
/// </summary>
public sealed class PushCryptographyTests
{
    /// <summary>
    /// The public key of the browser in the example of RFC 8291.
    /// </summary>
    private const string Receiver = "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4";

    /// <summary>
    /// The secret of the browser in the example of RFC 8291.
    /// </summary>
    private const string Auth = "BTBZMqHH6r4Tts7J_aSIgg";

    [Fact]
    public void The_example_of_rfc_8291_comes_out_byte_for_byte()
    {
        var point = Base64Url.DecodeFromChars("BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8");
        using var sender = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = Base64Url.DecodeFromChars("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw"),
            Q = new ECPoint { X = point[1..33], Y = point[33..] },
        });

        var body = PushEncryption.Encrypt("When I grow up, I want to be a watermelon"u8, PushKeys.Read(Receiver), PushKeys.Read(Auth), sender, Base64Url.DecodeFromChars("DGv6ra1nlYgDCS1FRnbzlw"));

        Assert.Equal(
            "DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPTpK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN",
            Base64Url.EncodeToString(body));
    }

    [Fact]
    public void Every_message_has_a_key_and_a_salt_of_its_own_and_fits_a_push_service()
    {
        using var browser = new SoftwareBrowser("https://fcm.googleapis.com/fcm/send/1");
        var (point, auth) = (PushKeys.Read(browser.Subscription.P256dh), PushKeys.Read(browser.Subscription.Auth));
        var text = new string('я', PushEncryption.MaxPlaintext / 2);

        var first = PushEncryption.Encrypt(Encoding.UTF8.GetBytes(text), point, auth);
        var second = PushEncryption.Encrypt(Encoding.UTF8.GetBytes(text), point, auth);

        Assert.Equal(text, browser.Read(first));
        Assert.NotEqual(first[..86], second[..86]);
        Assert.True(first.Length <= 4096);
        Assert.Throws<ArgumentOutOfRangeException>(() => PushEncryption.Encrypt(new byte[PushEncryption.MaxPlaintext + 1], point, auth));
    }

    [Fact]
    public void A_token_names_the_push_service_the_contact_and_an_end_within_a_day_and_verifies_with_the_public_key()
    {
        var key = new VapidKey(VapidKey.Create());
        var now = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

        var parts = key.Sign("https://fcm.googleapis.com", "https://odc.example.com/contacts", now).Split('.');

        Assert.Equal(3, parts.Length);
        Assert.Equal("""{"typ":"JWT","alg":"ES256"}""", Encoding.UTF8.GetString(Base64Url.DecodeFromChars(parts[0])));
        var claims = JsonElement.Parse(Base64Url.DecodeFromChars(parts[1]));
        Assert.Equal("https://fcm.googleapis.com", claims.GetProperty("aud").GetString());
        Assert.Equal("https://odc.example.com/contacts", claims.GetProperty("sub").GetString());
        Assert.Equal(now.AddHours(12).ToUnixTimeSeconds(), claims.GetProperty("exp").GetInt64());

        var point = Base64Url.DecodeFromChars(key.PublicKey);
        Assert.True(P256Point.IsValid(point));
        using var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = point[1..33], Y = point[33..] } });
        var signature = Base64Url.DecodeFromChars(parts[2]);
        Assert.Equal(64, signature.Length);
        Assert.True(verifier.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc", true)]
    [InlineData("https://web.push.apple.com/abc", true)]
    [InlineData("https://db5p.notify.windows.com/w/?token=abc", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://fcm.googleapis.com:8443/fcm/send/abc", false)]
    [InlineData("https://user@fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://fcm.googleapis.com.example.com/abc", false)]
    [InlineData("https://notify.windows.com/abc", false)]
    [InlineData("https://xnotify.windows.com/abc", false)]
    [InlineData("https://127.0.0.1/abc", false)]
    [InlineData("https://example.com/#fcm.googleapis.com", false)]
    [InlineData("/fcm/send/abc", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_the_known_push_services_are_called(string? endpoint, bool isTaken)
        => Assert.Equal(isTaken, PushAddress.Find(endpoint, new PushOptions().ListHosts()) is not null);

    [Fact]
    public void Keys_that_are_none_are_refused()
    {
        Assert.Equal((Receiver, Auth), PushKeys.Find(Receiver, Auth));

        var moved = Base64Url.DecodeFromChars(Receiver);
        moved[^1] ^= 1;
        var compressed = Base64Url.DecodeFromChars(Receiver);
        compressed[0] = 3;
        string?[] refused = [null, string.Empty, "not a key", Auth, Base64Url.EncodeToString(moved), Base64Url.EncodeToString(compressed), Base64Url.EncodeToString([4, .. new byte[64]])];
        Assert.All(refused, static key => Assert.Null(PushKeys.Find(key, Auth)));
        Assert.Null(PushKeys.Find(Receiver, Receiver));
        Assert.Null(PushKeys.Find(Receiver, null));
    }

    [Theory]
    [InlineData("https://odc.example.com/contacts", true)]
    [InlineData("mailto:admin@example.com", true)]
    [InlineData("http://odc.example.com", false)]
    [InlineData("admin", false)]
    public void The_contact_is_an_address_or_a_page(string subject, bool isTaken)
        => Assert.Equal(isTaken, !new PushOptions { Subject = subject }.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(new object())).Any());
}
