using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// A browser with a passkey authenticator (WebAuthn Level 3) written for the tests: it makes a P-256 key for the options of
/// a registration and signs the challenge of a sign-in, like a phone or a password manager. Everything a hostile browser
/// could change (the origin, the host, the flags, the counter, the account it names) can be set.
/// </summary>
public sealed class SoftwarePasskey : IDisposable
{
    /// <summary>
    /// The person was present (touched the device).
    /// </summary>
    private const byte UserPresent = 0x01;

    /// <summary>
    /// The device verified the person (PIN, fingerprint, face).
    /// </summary>
    private const byte UserVerified = 0x04;

    /// <summary>
    /// The credential data follows (a registration).
    /// </summary>
    private const byte AttestedData = 0x40;

    /// <summary>
    /// The private key.
    /// </summary>
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>
    /// Gets the credential's identifier.
    /// </summary>
    public byte[] CredentialId { get; } = RandomNumberGenerator.GetBytes(32);

    /// <summary>
    /// Gets or sets the origin of the page that asks.
    /// </summary>
    public string Origin { get; set; } = "https://localhost";

    /// <summary>
    /// Gets or sets the host the passkey belongs to.
    /// </summary>
    public string Host { get; set; } = "localhost";

    /// <summary>
    /// Gets or sets a value indicating whether the device verifies the person.
    /// </summary>
    public bool VerifiesPerson { get; set; } = true;

    /// <summary>
    /// Gets or sets the signature counter (0: the device keeps none).
    /// </summary>
    public uint Counter { get; set; }

    /// <summary>
    /// Gets or sets the account the passkey names, as the registration gave it.
    /// </summary>
    public string? UserHandle { get; set; }

    /// <summary>
    /// Answers the options of a registration.
    /// </summary>
    /// <param name="options">The options (<c>PublicKeyCredentialCreationOptionsJSON</c>).</param>
    /// <returns>The answer (<c>RegistrationResponseJSON</c>).</returns>
    public string Register(string options)
    {
        var json = JsonNode.Parse(options)!;
        UserHandle = json["user"]!["id"]!.GetValue<string>();
        var point = _key.ExportParameters(includePrivateParameters: false).Q;

        // The COSE key {1: 2, 3: -7, -1: 1, -2: x, -3: y} and the attestation {"fmt": "none", "attStmt": {}, "authData": …}.
        byte[] cose = [0xA5, 0x01, 0x02, 0x03, 0x26, 0x20, 0x01, 0x21, 0x58, 0x20, .. point.X!, 0x22, 0x58, 0x20, .. point.Y!];
        byte[] credential = [.. new byte[16], 0x00, (byte)CredentialId.Length, .. CredentialId, .. cose];
        byte[] data = [.. AuthenticatorData(AttestedData), .. credential];
        byte[] attestation =
        [
            0xA3,
            0x63, .. "fmt"u8, 0x64, .. "none"u8,
            0x67, .. "attStmt"u8, 0xA0,
            0x68, .. "authData"u8, 0x58, (byte)data.Length, .. data,
        ];
        return Answer(new JsonObject
        {
            ["clientDataJSON"] = Base64Url.EncodeToString(ClientData("webauthn.create", json)),
            ["attestationObject"] = Base64Url.EncodeToString(attestation),
            ["transports"] = new JsonArray("internal", "hybrid"),
        });
    }

    /// <summary>
    /// Answers the options of a sign-in.
    /// </summary>
    /// <param name="options">The options (<c>PublicKeyCredentialRequestOptionsJSON</c>).</param>
    /// <returns>The answer (<c>AuthenticationResponseJSON</c>).</returns>
    public string SignIn(string options)
    {
        var client = ClientData("webauthn.get", JsonNode.Parse(options)!);
        var data = AuthenticatorData(0);
        byte[] signed = [.. data, .. SHA256.HashData(client)];
        return Answer(new JsonObject
        {
            ["clientDataJSON"] = Base64Url.EncodeToString(client),
            ["authenticatorData"] = Base64Url.EncodeToString(data),
            ["signature"] = Base64Url.EncodeToString(_key.SignData(signed, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)),
            ["userHandle"] = UserHandle,
        });
    }

    /// <inheritdoc />
    public void Dispose() => _key.Dispose();

    /// <summary>
    /// What the browser says about the request.
    /// </summary>
    /// <param name="type">The ceremony.</param>
    /// <param name="options">The options with the challenge.</param>
    /// <returns>The UTF-8 JSON.</returns>
    private byte[] ClientData(string type, JsonNode options) => JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
    {
        ["type"] = type,
        ["challenge"] = options["challenge"]!.GetValue<string>(),
        ["origin"] = Origin,
        ["crossOrigin"] = false,
    });

    /// <summary>
    /// What the device says: the host, the flags and the counter.
    /// </summary>
    /// <param name="flags">More flags.</param>
    /// <returns>The bytes.</returns>
    private byte[] AuthenticatorData(byte flags)
    {
        var counter = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(counter, Counter);
        var all = (byte)(flags | UserPresent | (VerifiesPerson ? UserVerified : 0));
        return [.. SHA256.HashData(Encoding.UTF8.GetBytes(Host)), all, .. counter];
    }

    /// <summary>
    /// Wraps an answer as the browser does.
    /// </summary>
    /// <param name="response">The authenticator's answer.</param>
    /// <returns>The JSON.</returns>
    private string Answer(JsonObject response)
    {
        var id = Base64Url.EncodeToString(CredentialId);
        return new JsonObject
        {
            ["id"] = id,
            ["rawId"] = id,
            ["type"] = "public-key",
            ["clientExtensionResults"] = new JsonObject(),
            ["authenticatorAttachment"] = "platform",
            ["response"] = response,
        }.ToJsonString();
    }
}
