using System.Security.Cryptography;

namespace ODC.Platform.Infrastructure.Identity.TwoFactor;

/// <summary>
/// A recovery code: thirteen random letters of Crockford's base 32, shown as <c>XXXX-XXXX-XXXXX</c> (audit AUTH-09; NIST
/// SP 800-63B-4 §4.2.1.1 asks for at least 64 bits, Identity's own codes have 47).
/// </summary>
internal static class RecoveryCode
{
    /// <summary>
    /// The random bits of a code.
    /// </summary>
    public const int Bits = Length * 5;

    /// <summary>
    /// The letters of a code.
    /// </summary>
    private const int Length = 13;

    /// <summary>
    /// The alphabet: no I, L, O and U, so nothing is mistaken for a digit.
    /// </summary>
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>
    /// Creates a code.
    /// </summary>
    /// <returns>The code as shown to its owner.</returns>
    public static string New()
    {
        var letters = new string(RandomNumberGenerator.GetItems<char>(Alphabet, Length));
        return $"{letters[..4]}-{letters[4..8]}-{letters[8..]}";
    }

    /// <summary>
    /// Brings a typed code to the form that is hashed: capital letters and digits only, I and L read as 1 and O as 0. The
    /// codes of earlier versions (Identity's) hold none of these, so the rule changes nothing of them.
    /// </summary>
    /// <param name="code">The typed code.</param>
    /// <returns>The letters.</returns>
    public static string Normalize(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return string.Concat(code.Where(char.IsAsciiLetterOrDigit).Select(static c => char.ToUpperInvariant(c) switch
        {
            'I' or 'L' => '1',
            'O' => '0',
            var letter => letter,
        }));
    }
}
