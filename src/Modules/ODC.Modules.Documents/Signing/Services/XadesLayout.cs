using System.Text;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The text of a file with XML signatures and the places where an archival form goes into it.
/// </summary>
/// <param name="Text">The text, without the byte order mark.</param>
/// <param name="Preamble">The byte order mark.</param>
/// <param name="Encoding">The encoding of the file.</param>
/// <param name="Signatures">The places of each signature, in document order.</param>
internal sealed record XadesLayout(string Text, byte[] Preamble, Encoding Encoding, IReadOnlyList<XadesSignaturePlaces> Signatures)
{
    /// <summary>
    /// Writes the file with a text put into every signature as the last of its unsigned properties; every other character stays.
    /// </summary>
    /// <param name="insertions">What goes into each signature.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The file.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    public byte[] With(IReadOnlyList<XadesInsertion> insertions, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(insertions);
        ArgumentNullException.ThrowIfNull(budget);
        var text = new StringBuilder(Text.Length);
        var at = 0;
        foreach (var (signature, insertion) in Signatures.Zip(insertions))
        {
            var place = signature.Insertion;
            text.Append(Text, at, place - at).Append(insertion.Write(signature.MissingContainers));
            at = place;
        }

        text.Append(Text, at, Text.Length - at);
        budget.Processed((long)text.Length * sizeof(char));
        return [.. Preamble, .. Encoding.GetBytes(text.ToString())];
    }
}
