using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// A text written in the cabinet with what is printed around it.
/// </summary>
/// <param name="Title">The title, above the text.</param>
/// <param name="Number">The registration number (empty: none is printed).</param>
/// <param name="Day">The day of registration (none: no date is printed).</param>
/// <param name="Organization">The organization, at the top of every page (empty: nothing is printed).</param>
/// <param name="Html">The clean HTML of the text.</param>
/// <param name="Letterhead">The letterhead it is printed on (none: the plain look of the cabinet).</param>
internal sealed record TextDocument(string Title, string Number, DateOnly? Day, string Organization, string Html, LetterheadText? Letterhead = null)
{
    /// <summary>
    /// The version of the look of the PDF: raise it with a change of the layout, so a file made before is made anew.
    /// </summary>
    private const string Layout = "text-1";

    /// <summary>
    /// The version of the look on a letterhead, raised in the same way.
    /// </summary>
    private const string LayoutOnLetterhead = "letterhead-1";

    /// <summary>
    /// The digest of a list of texts, none of which can pass into another.
    /// </summary>
    /// <param name="parts">The texts.</param>
    /// <returns>The lowercase hexadecimal SHA-256.</returns>
    public static string DigestOf(IEnumerable<string> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var length = new byte[sizeof(int)];
        foreach (var part in parts)
        {
            var bytes = Encoding.UTF8.GetBytes(part);
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// The digest of everything the PDF is made of.
    /// </summary>
    /// <returns>The digest.</returns>
    public string Digest()
    {
        var day = Day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        return Letterhead is null
            ? DigestOf([Layout, Title, Number, day, Organization, Html])
            : DigestOf([LayoutOnLetterhead, Title, Number, day, Organization, Html, .. Letterhead.Parts()]);
    }
}
