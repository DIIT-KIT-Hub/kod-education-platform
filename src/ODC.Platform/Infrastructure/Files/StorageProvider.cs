namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Where the private files are kept (<c>Storage:Provider</c>).
/// </summary>
public enum StorageProvider
{
    /// <summary>
    /// The folder <c>Storage:PrivateRoot</c>, on the server's disk or one every server shares (the default).
    /// </summary>
    Folder,

    /// <summary>
    /// A bucket of an S3-compatible object storage (<see cref="S3Options"/>).
    /// </summary>
    S3,
}
