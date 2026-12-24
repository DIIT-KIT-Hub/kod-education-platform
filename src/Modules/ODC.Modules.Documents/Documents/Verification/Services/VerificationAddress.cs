using ODC.Platform.Shared.Domain.Organization;

namespace ODC.Modules.Documents.Documents.Verification.Services;

/// <summary>
/// What the public address of a document ends with: the organization's code, a dash and the document's code in groups of
/// four (<c>KOD-7Q2M-…</c>). An organization's code may hold dashes itself, but a document's code always has
/// <see cref="CodeLength"/> symbols without the dashes of its groups, so it is read from the end and nothing is ambiguous.
/// </summary>
/// <param name="OrganizationCode">The organization's code.</param>
/// <param name="Code">The document's code, without the dashes of its groups.</param>
internal sealed record VerificationAddress(string OrganizationCode, string Code)
{
    /// <summary>
    /// The symbols of a code: Crockford's base 32, without the letters easily taken for a digit or for another letter.
    /// </summary>
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>
    /// The symbols of a code: 160 random bits, 5 in each.
    /// </summary>
    public const int CodeLength = 32;

    /// <summary>
    /// The longest text read (an address typed with spaces has room).
    /// </summary>
    public const int MaxLength = 128;

    /// <summary>
    /// The symbols between two dashes.
    /// </summary>
    private const int GroupLength = 4;

    /// <summary>
    /// Reads an address as it was scanned or typed: the case, spaces and the dashes of the groups do not matter, and the
    /// letters I and L stand for 1, O for 0.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The address, or <see langword="null"/> for a text that cannot be one.</returns>
    public static VerificationAddress? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength)
        {
            return null;
        }

        var symbols = new char[CodeLength];
        var missing = CodeLength;
        var position = text.Length;
        while (missing > 0)
        {
            if (position == 0)
            {
                return null;
            }

            position--;
            var symbol = text[position];
            if (symbol == '-' || char.IsWhiteSpace(symbol))
            {
                continue;
            }

            if (SymbolOf(symbol) is not { } known)
            {
                return null;
            }

            missing--;
            symbols[missing] = known;
        }

        // One dash ends the organization's code, whose own last character may be another.
        var organization = text[..position].Trim();
        return organization.Length is > 1 and <= OrganizationUnit.CodeMaxLength + 1 && organization[^1] == '-'
            ? new VerificationAddress(organization[..^1], new string(symbols))
            : null;
    }

    /// <summary>
    /// Writes a code in groups, for people.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The groups with dashes between them.</returns>
    public static string Group(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return string.Join('-', code.Chunk(GroupLength).Select(static group => new string(group)));
    }

    /// <inheritdoc />
    public override string ToString() => $"{OrganizationCode}-{Group(Code)}";

    /// <summary>
    /// The symbol a typed character stands for.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>The symbol, or <see langword="null"/> when no code holds it.</returns>
    private static char? SymbolOf(char character)
    {
        var symbol = char.ToUpperInvariant(character) switch
        {
            'I' or 'L' => '1',
            'O' => '0',
            var other => other,
        };
        return Alphabet.Contains(symbol, StringComparison.Ordinal) ? symbol : null;
    }
}
