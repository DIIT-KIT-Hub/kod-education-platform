namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The rules of an international bank account number (ISO 13616): its length and its check digits (modulo 97).
/// </summary>
internal static class IbanCode
{
    /// <summary>
    /// The length of a Ukrainian one.
    /// </summary>
    public const int UkrainianLength = 29;

    /// <summary>
    /// What the remainder of a right one is.
    /// </summary>
    private const int Right = 1;

    /// <summary>
    /// The divisor.
    /// </summary>
    private const int Divisor = 97;

    /// <summary>
    /// How many characters, the country and the check digits, are counted last.
    /// </summary>
    private const int Head = 4;

    /// <summary>
    /// Whether a text is a Ukrainian account with right check digits.
    /// </summary>
    /// <param name="code">The code without spaces, in capitals.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsValid(ReadOnlySpan<char> code)
    {
        if (code.Length != UkrainianLength || !code.StartsWith("UA", StringComparison.Ordinal) || !char.IsAsciiDigit(code[2]) || !char.IsAsciiDigit(code[3]))
        {
            return false;
        }

        var remainder = 0;
        for (var i = 0; i < code.Length; i++)
        {
            var character = code[(i + Head) % code.Length];
            if (char.IsAsciiDigit(character))
            {
                remainder = ((remainder * 10) + character - '0') % Divisor;
            }
            else if (char.IsAsciiLetterUpper(character))
            {
                remainder = ((remainder * 100) + character - 'A' + 10) % Divisor;
            }
            else
            {
                return false;
            }
        }

        return remainder == Right;
    }
}
