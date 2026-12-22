using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ODC.Platform.Infrastructure.Identity.TwoFactor;

/// <summary>
/// The unused recovery codes of an account as they are stored (audit AUTH-09; NIST SP 800-63B-4 §3.1.2.2): the salt of the
/// set and a PBKDF2-HMAC-SHA512 hash of each code, so whoever reads the database — even with the keys of Data Protection,
/// which encrypts the value as well — learns no code. One salt per set: a typed code is hashed once, not once for each
/// code left. The codes are random, so their hash needs no more than <see cref="Iterations"/>.
/// </summary>
/// <remarks>
/// A set an earlier version wrote holds the codes themselves. It keeps working: a typed code is looked for among them, and
/// the first one used writes the rest as hashes; a new set replaces it whole.
/// </remarks>
internal sealed class RecoveryCodeSet
{
    /// <summary>
    /// The iterations of a hash.
    /// </summary>
    public const int Iterations = 20_000;

    /// <summary>
    /// The prefix of a set of hashes.
    /// </summary>
    private const string Prefix = "h1:";

    /// <summary>
    /// The separator of the codes (Identity's).
    /// </summary>
    private const char Separator = ';';

    /// <summary>
    /// The length of the salt in bytes.
    /// </summary>
    private const int SaltSize = 16;

    /// <summary>
    /// The length of a hash in bytes.
    /// </summary>
    private const int HashSize = 32;

    /// <summary>
    /// The salt, or <see langword="null"/> of a set that holds the codes themselves.
    /// </summary>
    private readonly byte[]? _salt;

    /// <summary>
    /// The hashes, or the codes of a set of an earlier version.
    /// </summary>
    private readonly IReadOnlyList<string> _entries;

    /// <summary>
    /// The iterations the hashes were made with.
    /// </summary>
    private readonly int _iterations;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecoveryCodeSet"/> class.
    /// </summary>
    /// <param name="salt">The salt, or <see langword="null"/> of a set that holds the codes themselves.</param>
    /// <param name="iterations">The iterations of the hashes.</param>
    /// <param name="entries">The hashes or the codes.</param>
    private RecoveryCodeSet(byte[]? salt, int iterations, IReadOnlyList<string> entries)
    {
        _salt = salt;
        _iterations = iterations;
        _entries = entries;
    }

    /// <summary>
    /// Gets the number of unused codes.
    /// </summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Makes a set of codes.
    /// </summary>
    /// <param name="codes">The codes.</param>
    /// <returns>The set with their hashes.</returns>
    public static RecoveryCodeSet Of(IEnumerable<string> codes)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        return new RecoveryCodeSet(salt, Iterations, [.. codes.Select(code => Hash(code, salt, Iterations))]);
    }

    /// <summary>
    /// Reads a stored set.
    /// </summary>
    /// <param name="value">The stored value (decrypted), or <see langword="null"/>.</param>
    /// <returns>The set; an empty one when there are no codes.</returns>
    public static RecoveryCodeSet Parse(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return new RecoveryCodeSet(null, Iterations, []);
        }

        if (!value.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return new RecoveryCodeSet(null, Iterations, value.Split(Separator, StringSplitOptions.RemoveEmptyEntries));
        }

        var parts = value[Prefix.Length..].Split(':', 3);
        return parts.Length == 3 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations) && iterations > 0
            ? new RecoveryCodeSet(Convert.FromBase64String(parts[1]), iterations, parts[2].Split(Separator, StringSplitOptions.RemoveEmptyEntries))
            : throw new FormatException("A stored set of recovery codes has an unknown form.");
    }

    /// <summary>
    /// Uses a code.
    /// </summary>
    /// <param name="code">The typed code.</param>
    /// <returns>The set without it (always of hashes), or <see langword="null"/> when it is no unused code.</returns>
    public RecoveryCodeSet? Without(string code)
    {
        var typed = _salt is null ? RecoveryCode.Normalize(code) : Hash(code, _salt, _iterations);
        var found = -1;
        for (var index = 0; index < _entries.Count; index++)
        {
            var entry = _salt is null ? RecoveryCode.Normalize(_entries[index]) : _entries[index];
            if (CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(entry), Encoding.UTF8.GetBytes(typed)))
            {
                found = index;
            }
        }

        if (found < 0 || typed.Length == 0)
        {
            return null;
        }

        var left = _entries.Where((_, index) => index != found).ToList();
        return _salt is null ? Of(left) : new RecoveryCodeSet(_salt, _iterations, left);
    }

    /// <summary>
    /// The form in which the set is stored (and encrypted).
    /// </summary>
    /// <returns>The value; empty for a set without codes.</returns>
    public string Format()
    {
        if (_entries.Count == 0)
        {
            return string.Empty;
        }

        return _salt is null
            ? string.Join(Separator, _entries)
            : string.Create(CultureInfo.InvariantCulture, $"{Prefix}{_iterations}:{Convert.ToBase64String(_salt)}:{string.Join(Separator, _entries)}");
    }

    /// <summary>
    /// Hashes a code.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="salt">The salt of the set.</param>
    /// <param name="iterations">The iterations.</param>
    /// <returns>The hash (base64).</returns>
    private static string Hash(string code, byte[] salt, int iterations)
        => Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(RecoveryCode.Normalize(code)), salt, iterations, HashAlgorithmName.SHA512, HashSize));
}
