using System.Text;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What a file with XAdES signatures gained over an earlier version, proven on their texts.
/// </summary>
/// <param name="Insertions">What was put into each signature, in document order.</param>
internal sealed record XadesAddition(IReadOnlyList<XadesInsertion> Insertions)
{
    /// <summary>
    /// Compares two versions: the new one must be the earlier one character for character, in the same encoding, with one
    /// insertion of the archival form at the end of the unsigned properties of each signature — every one with its archive
    /// time-stamp last — and nothing else.
    /// </summary>
    /// <param name="was">The earlier version.</param>
    /// <param name="now">The new one.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>What was added, or <see langword="null"/> when the new version differs in anything else.</returns>
    /// <exception cref="XadesLimitException">A file goes beyond a limit.</exception>
    public static XadesAddition? Between(byte[] was, byte[] now, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(was);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(budget);
        if (XadesDocument.LayoutOf(was, budget) is not { } before || XadesDocument.LayoutOf(now, budget) is not { } after
            || !before.Preamble.AsSpan().SequenceEqual(after.Preamble) || before.Signatures.Count != after.Signatures.Count)
        {
            return null;
        }

        var insertions = new List<XadesInsertion>(before.Signatures.Count);
        var rest = new StringBuilder(before.Text.Length);
        var at = 0;
        foreach (var (earlier, later) in before.Signatures.Zip(after.Signatures))
        {
            if (RegionOf(earlier, later) is not { } region
                || XadesInsertion.Read(after.Text[region.Start..region.End], earlier.MissingContainers, budget) is not { Token: not null } insertion
                || !insertion.Values.AreSound || !insertion.StampData.AreSound)
            {
                return null;
            }

            insertions.Add(insertion);
            rest.Append(after.Text, at, region.Start - at);
            at = region.End;
        }

        rest.Append(after.Text, at, after.Text.Length - at);
        budget.Processed(2L * after.Text.Length * sizeof(char));
        return rest.Length == before.Text.Length && rest.Equals(before.Text.AsSpan()) ? new XadesAddition(insertions) : null;
    }

    /// <summary>
    /// Where the insertion into a signature stands in the new version.
    /// </summary>
    /// <param name="earlier">The signature in the earlier version.</param>
    /// <param name="later">The same one in the new version.</param>
    /// <returns>The place, or <see langword="null"/> when nothing was inserted there.</returns>
    private static (int Start, int End)? RegionOf(XadesSignaturePlaces earlier, XadesSignaturePlaces later)
    {
        if (earlier.MissingContainers == 2)
        {
            return later.Unsigned is { } unsigned ? (unsigned.Start, unsigned.End) : null;
        }

        if (later.Properties is not { } properties)
        {
            return null;
        }

        if (earlier.Properties is not { } known)
        {
            return (properties.Start, properties.End);
        }

        return properties.Children.Count > known.Children.Count ? (properties.Children[known.Children.Count].Start, properties.ContentEnd) : null;
    }
}
