namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A file an ASiC manifest names. The manifest gives a URI and the container an entry's name, and the two are not always
/// the same letters (review R3-D01): the signing library writes the URI percent-encoded — a Cyrillic letter, a space, a
/// plus sign — and leaves the entry's name as it is. So the URI is resolved to the entry once, as the manifest is read
/// (<see cref="EntryOf"/>), and everything after that — whether the container holds the file, whether a manifest names
/// one twice, which digest belongs to which file — goes by the entry's name.
/// </summary>
/// <param name="Uri">The file as the manifest writes it.</param>
/// <param name="Entry">The name of the entry of the container it stands for; <see langword="null"/> when the container
/// holds no such entry.</param>
/// <param name="Algorithm">The digest algorithm.</param>
/// <param name="Digest">The digest.</param>
internal sealed record AsicReference(string Uri, string? Entry, string Algorithm, byte[] Digest)
{
    /// <summary>
    /// Finds the entry a URI of a manifest stands for: the entry named by the URI with its percent-encoding undone, when
    /// that differs from the URI and the container holds such an entry, else the entry named by the URI letter for
    /// letter. One URI stands for one entry, and always the same one: where a container holds both <c>a b.txt</c> and
    /// <c>a%20b.txt</c>, the URI <c>a%20b.txt</c> is the first and <c>a%2520b.txt</c> the second.
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <param name="entries">The entries of the container.</param>
    /// <returns>The entry's name, or <see langword="null"/> when the container holds none the URI stands for.</returns>
    public static string? EntryOf(string uri, IReadOnlyDictionary<string, byte[]> entries)
    {
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(entries);
        string unescaped;
        try
        {
            unescaped = System.Uri.UnescapeDataString(uri);
        }
        catch (UriFormatException)
        {
            unescaped = uri;
        }

        if (!string.Equals(unescaped, uri, StringComparison.Ordinal) && entries.ContainsKey(unescaped))
        {
            return unescaped;
        }

        return entries.ContainsKey(uri) ? uri : null;
    }
}
