using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The files that go with a document. Whatever new file a document gets has to be named here (a test compares it with the
/// model), or it would stay in the storage after the document is destroyed.
/// </summary>
internal static class DestroyedFiles
{
    /// <summary>
    /// The storage keys of every file of a document: its own, the one last sent, those of its signatures, of the annulled
    /// ones and of the versions they signed.
    /// </summary>
    /// <param name="document">The document with its signatures, annulled signatures and sent version.</param>
    /// <returns>The keys.</returns>
    public static IEnumerable<string> KeysOf(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Keys(document);
    }

    /// <summary>
    /// Goes through the storage keys of a document's files.
    /// </summary>
    /// <param name="document">The document with its signatures, annulled signatures and sent version.</param>
    /// <returns>The keys.</returns>
    private static IEnumerable<string> Keys(Document document)
    {
        yield return document.File.StorageKey;
        if (document.SentVersion is { } sent)
        {
            yield return sent.File.StorageKey;
        }

        foreach (var signature in document.Signatures)
        {
            yield return signature.File.StorageKey;
        }

        foreach (var annulled in document.AnnulledSignatures)
        {
            yield return annulled.File.StorageKey;
            yield return annulled.SignedFile.StorageKey;
        }
    }
}
