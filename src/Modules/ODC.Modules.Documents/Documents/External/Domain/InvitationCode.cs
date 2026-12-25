using System.Security.Cryptography;
using System.Text;
using ODC.Platform.Shared.Domain.Organization;

namespace ODC.Modules.Documents.Documents.External.Domain;

/// <summary>
/// The code of an invitation as a letter gives it: the organization's code, then 125 random bits in five groups of five
/// symbols (Crockford's base 32), <c>ORG-XXXXX-XXXXX-XXXXX-XXXXX-XXXXX</c>.
/// </summary>
/// <param name="OrganizationCode">The code of the organization.</param>
/// <param name="Secret">The random symbols, without groups.</param>
internal sealed record InvitationCode(string OrganizationCode, string Secret)
{
    /// <summary>
    /// The longest text read (one typed with spaces has room).
    /// </summary>
    public const int MaxLength = 128;

    /// <summary>
    /// The random symbols, 5 bits in each.
    /// </summary>
    public const int SecretLength = 25;

    /// <summary>
    /// The symbols between two dashes.
    /// </summary>
    private const int GroupLength = 5;

    /// <summary>
    /// The symbols (Crockford's base 32: no I, L, O, U).
    /// </summary>
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>
    /// Gets the hash no code has: what is looked up when there is nothing to look up.
    /// </summary>
    public static string HashOfNothing { get; } = new('X', ExternalInvitation.HashLength);

    /// <summary>
    /// Gets the hash the invitation is found by.
    /// </summary>
    public string Hash => HashOf(Secret);

    /// <summary>
    /// Makes the random part of a new code.
    /// </summary>
    /// <returns>The symbols, without groups.</returns>
    public static string Create() => RandomNumberGenerator.GetString(Alphabet, SecretLength);

    /// <summary>
    /// The hash of the random part.
    /// </summary>
    /// <param name="secret">The symbols, without groups.</param>
    /// <returns>The SHA-256 (hexadecimal, lower case).</returns>
    public static string HashOf(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(secret)));

    /// <summary>
    /// Reads a code as it was typed or pasted: the case, spaces and the dashes of the groups do not matter, and the letters I
    /// and L stand for 1, O for 0.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The code, or <see langword="null"/> for a text that cannot be one.</returns>
    public static InvitationCode? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength)
        {
            return null;
        }

        var symbols = new char[SecretLength];
        var missing = SecretLength;
        var position = text.Length;
        while (missing > 0)
        {
            if (position == 0)
            {
                return null;
            }

            position--;
            var typed = text[position];
            if (typed == '-' || char.IsWhiteSpace(typed))
            {
                continue;
            }

            if (SymbolOf(typed) is not { } symbol)
            {
                return null;
            }

            missing--;
            symbols[missing] = symbol;
        }

        // One dash ends the organization's code.
        var organization = text[..position].Trim();
        return organization.Length is > 1 and <= OrganizationUnit.CodeMaxLength + 1 && organization[^1] == '-'
            ? new InvitationCode(organization[..^1].Trim().ToUpperInvariant(), new string(symbols))
            : null;
    }

    /// <inheritdoc />
    public override string ToString() => $"{OrganizationCode}-{string.Join('-', Secret.Chunk(GroupLength).Select(static group => new string(group)))}";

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
