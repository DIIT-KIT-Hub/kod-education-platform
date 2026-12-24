using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Identity.DeviceBinding;

/// <summary>
/// The challenges a browser signs with the key of its device. The server keeps none: a challenge is a Data Protection token
/// (authenticated encryption, so nobody makes or changes one) that carries what it is for, the sign-in, the generation of
/// its refresh token and its end on the application's clock, the one clock of the tokens. A renewal answers only the
/// challenge of the current generation and moves the generation on, so its proof works once.
/// </summary>
/// <param name="dataProtection">The Data Protection provider.</param>
/// <param name="options">How long a challenge is in force.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class DeviceChallenges(IDataProtectionProvider dataProtection, IOptions<DeviceBindingOptions> options, TimeProvider timeProvider)
{
    /// <summary>
    /// The Data Protection purpose of the challenges.
    /// </summary>
    public const string Purpose = "ODC.Identity.DeviceBinding.Challenge.v1";

    /// <summary>
    /// The length of the random part: two challenges are never the same.
    /// </summary>
    private const int RandomLength = 16;

    /// <summary>
    /// Where the sign-in stands: after the kind and the end.
    /// </summary>
    private const int FamilyOffset = 1 + sizeof(long);

    /// <summary>
    /// Where the generation stands: after the identifier of the sign-in.
    /// </summary>
    private const int GenerationOffset = FamilyOffset + 16;

    /// <summary>
    /// Where the random part stands.
    /// </summary>
    private const int RandomOffset = GenerationOffset + sizeof(int);

    /// <summary>
    /// Protects the challenges.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <summary>
    /// Issues a challenge.
    /// </summary>
    /// <param name="kind">What it may be answered for.</param>
    /// <param name="familyId">The sign-in.</param>
    /// <param name="generation">The current generation of its refresh token.</param>
    /// <returns>The challenge, in base64url.</returns>
    public string Issue(DeviceChallengeKind kind, Guid familyId, int generation)
    {
        var content = new byte[RandomOffset + RandomLength];
        content[0] = (byte)kind;
        BinaryPrimitives.WriteInt64BigEndian(content.AsSpan(1), (timeProvider.GetUtcNow() + options.Value.ChallengeLifetime).ToUnixTimeMilliseconds());
        familyId.TryWriteBytes(content.AsSpan(FamilyOffset));
        BinaryPrimitives.WriteInt32BigEndian(content.AsSpan(GenerationOffset), generation);
        RandomNumberGenerator.Fill(content.AsSpan(RandomOffset));
        return Base64Url.EncodeToString(_protector.Protect(content));
    }

    /// <summary>
    /// Reads a challenge that came back.
    /// </summary>
    /// <param name="challenge">The challenge.</param>
    /// <returns>What it was issued for, or <see langword="null"/> when it is none of this cabinet's or no longer in force.</returns>
    public DeviceChallenge? Read(string challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        byte[] content;
        try
        {
            content = _protector.Unprotect(Base64Url.DecodeFromChars(challenge));
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return null;
        }

        if (content.Length != RandomOffset + RandomLength
            || BinaryPrimitives.ReadInt64BigEndian(content.AsSpan(1)) <= timeProvider.GetUtcNow().ToUnixTimeMilliseconds())
        {
            return null;
        }

        return new DeviceChallenge(
            (DeviceChallengeKind)content[0],
            new Guid(content.AsSpan(FamilyOffset, GenerationOffset - FamilyOffset)),
            BinaryPrimitives.ReadInt32BigEndian(content.AsSpan(GenerationOffset)));
    }
}
