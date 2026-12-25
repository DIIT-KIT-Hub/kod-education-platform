namespace ODC.Modules.Documents.Documents.External.Queries.DownloadExternalFile;

/// <summary>
/// What an invited person downloads.
/// </summary>
public enum ExternalFileKind
{
    /// <summary>
    /// The file they are asked to sign.
    /// </summary>
    Document = 0,

    /// <summary>
    /// The newest version with every signature, where signatures are added to one file; else their own signature.
    /// </summary>
    Signed = 1,
}
