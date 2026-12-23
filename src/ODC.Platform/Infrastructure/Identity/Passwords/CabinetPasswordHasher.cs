using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.Passwords;

/// <summary>
/// Identity's password hasher (PBKDF2-HMAC-SHA512, <see cref="Iterations"/>) over the normalized password
/// (<see cref="PasswordText"/>), whose every check costs the same work (audit AUTH-07): a hash made with fewer iterations is
/// checked with them and the difference is worked off, so the time of an answer tells neither such an account from one with
/// a new hash nor from an address without an account (the sign-in hashes a password for those as well).
/// </summary>
internal sealed class CabinetPasswordHasher : PasswordHasher<User>
{
    /// <summary>
    /// The iterations of a new hash (OWASP Password Storage Cheat Sheet for PBKDF2-HMAC-SHA512).
    /// </summary>
    public const int Iterations = 220_000;

    /// <summary>
    /// The first byte of a hash of Identity's current format, which names its own iterations.
    /// </summary>
    private const byte CurrentFormat = 0x01;

    /// <summary>
    /// The iterations of Identity's first format (ASP.NET Identity 2).
    /// </summary>
    private const int FirstFormatIterations = 1000;

    /// <summary>
    /// The iterations of a new hash.
    /// </summary>
    private readonly int _iterations;

    /// <summary>
    /// Initializes a new instance of the <see cref="CabinetPasswordHasher"/> class.
    /// </summary>
    /// <param name="options">The hashing options.</param>
    public CabinetPasswordHasher(IOptions<PasswordHasherOptions> options)
        : base(options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _iterations = options.Value.IterationCount;
    }

    /// <inheritdoc />
    public override string HashPassword(User user, string password) => base.HashPassword(user, PasswordText.Normalize(password));

    /// <inheritdoc />
    public override PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword)
    {
        ArgumentNullException.ThrowIfNull(hashedPassword);
        var normalized = PasswordText.Normalize(providedPassword);
        var cost = IterationsOf(hashedPassword);
        var result = base.VerifyHashedPassword(user, hashedPassword, normalized);
        var spent = cost;
        if (result == PasswordVerificationResult.Failed && cost < _iterations && !string.Equals(normalized, providedPassword, StringComparison.Ordinal))
        {
            // A hash made before the passwords were normalized: of the password exactly as it was typed then.
            result = base.VerifyHashedPassword(user, hashedPassword, providedPassword);
            spent += cost;
        }

        if (spent < _iterations)
        {
            _ = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(normalized), RandomNumberGenerator.GetBytes(16), _iterations - spent, HashAlgorithmName.SHA512, 32);
        }

        return result;
    }

    /// <summary>
    /// Reads the iterations a hash was made with.
    /// </summary>
    /// <param name="hashedPassword">The stored hash.</param>
    /// <returns>The iterations; 0 for a value that is no hash.</returns>
    internal static int IterationsOf(string hashedPassword)
    {
        var bytes = new byte[((hashedPassword.Length * 3) + 3) / 4];
        if (!Convert.TryFromBase64String(hashedPassword, bytes, out var length) || length == 0)
        {
            return 0;
        }

        if (bytes[0] != CurrentFormat)
        {
            return bytes[0] == 0 ? FirstFormatIterations : 0;
        }

        // The format: 0x01, the pseudorandom function, the iterations and the length of the salt (big-endian), then both.
        return length < 13 ? 0 : (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(5, 4)), int.MaxValue);
    }
}
