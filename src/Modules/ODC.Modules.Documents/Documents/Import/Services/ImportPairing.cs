namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// Pairs the files of an import by their names: <c>contract.pdf.p7s</c> is the signature of <c>contract.pdf</c>, and so is
/// <c>contract.p7s</c> when exactly one other file is called <c>contract</c>.
/// </summary>
internal static class ImportPairing
{
    /// <summary>
    /// The extensions of files that hold a signature.
    /// </summary>
    private static readonly string[] SignatureExtensions = [".p7s", ".p7m", ".xml", ".xades"];

    /// <summary>
    /// Pairs the files.
    /// </summary>
    /// <param name="names">The names of the files.</param>
    /// <returns>Each signed file with its original (by their places), in the order of the signed files.</returns>
    public static List<(int Signed, int? Original)> Pair(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var originals = new Dictionary<int, int>();
        for (var i = 0; i < names.Count; i++)
        {
            if (FindOriginal(names, i) is { } original && !originals.ContainsValue(original))
            {
                originals.Add(i, original);
            }
        }

        var pairs = new List<(int Signed, int? Original)>();
        for (var i = 0; i < names.Count; i++)
        {
            if (!originals.ContainsValue(i))
            {
                pairs.Add((i, originals.TryGetValue(i, out var original) ? original : null));
            }
        }

        return pairs;
    }

    /// <summary>
    /// Finds the file a signature file is named after.
    /// </summary>
    /// <param name="names">The names.</param>
    /// <param name="signature">The place of the signature file.</param>
    /// <returns>The place of its original, or <see langword="null"/>.</returns>
    private static int? FindOriginal(IReadOnlyList<string> names, int signature)
    {
        var name = names[signature];
        if (!IsSignature(name))
        {
            return null;
        }

        var stem = Path.GetFileNameWithoutExtension(name);
        var exact = Enumerable.Range(0, names.Count).Where(i => i != signature && string.Equals(names[i], stem, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 1)
        {
            return exact[0];
        }

        var alike = Enumerable.Range(0, names.Count)
            .Where(i => i != signature && !IsSignature(names[i]) && string.Equals(Path.GetFileNameWithoutExtension(names[i]), stem, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return exact.Count == 0 && alike.Count == 1 ? alike[0] : null;
    }

    /// <summary>
    /// Whether a file is a signature by its name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsSignature(string name) => SignatureExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);
}
