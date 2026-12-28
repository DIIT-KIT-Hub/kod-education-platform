namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The manifest of a CAdES signature in an ASiC-E container (ETSI EN 319 162-1, <c>ASiCManifest</c>): the signature it belongs to and
/// the files it names with their digests.
/// </summary>
/// <param name="Bytes">The manifest as the container holds it (what the signature signs).</param>
/// <param name="Signature">The signature file it belongs to.</param>
/// <param name="References">The files it names.</param>
internal sealed record AsicManifest(byte[] Bytes, string Signature, IReadOnlyList<AsicReference> References)
{
    /// <summary>
    /// Reads a manifest. One that names no signature or several, or a file without its digest, is no readable manifest: what it
    /// leaves out must not pass unnoticed (review R3-C02). Every file it names is resolved to the entry of the container it
    /// stands for (<see cref="AsicReference.EntryOf"/>, review R3-D01: the library writes the name percent-encoded).
    /// </summary>
    /// <param name="xml">The manifest.</param>
    /// <param name="entries">The entries of the container the manifest lies in.</param>
    /// <param name="budget">The budget of the check: the manifest is read within it.</param>
    /// <returns>The manifest, or <see langword="null"/> when it cannot be read.</returns>
    /// <exception cref="XadesLimitException">The manifest goes beyond a limit.</exception>
    public static AsicManifest? Read(byte[] xml, IReadOnlyDictionary<string, byte[]> entries, XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(budget);
        if (XadesDocument.LoadPlain(xml, budget) is not { } root
            || root.Descendants().Where(static e => e.Name.LocalName == "SigReference").ToList() is not [var named]
            || (string?)named.Attribute("URI") is not { } signature)
        {
            return null;
        }

        var references = new List<AsicReference>();
        foreach (var reference in root.Descendants().Where(static e => e.Name.LocalName == "DataObjectReference"))
        {
            budget.Step();
            var algorithm = (string?)reference.Descendants().FirstOrDefault(static e => e.Name.LocalName == "DigestMethod")?.Attribute("Algorithm");
            var digest = Base64(reference.Descendants().FirstOrDefault(static e => e.Name.LocalName == "DigestValue")?.Value);
            if ((string?)reference.Attribute("URI") is not { } uri || algorithm is null || digest is null)
            {
                return null;
            }

            references.Add(new AsicReference(uri, AsicReference.EntryOf(uri, entries), algorithm, digest));
        }

        return new AsicManifest(xml, signature, references);
    }

    /// <summary>
    /// Decodes Base64 text (with any white space).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    private static byte[]? Base64(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(string.Concat(text.Where(static c => !char.IsWhiteSpace(c))));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
