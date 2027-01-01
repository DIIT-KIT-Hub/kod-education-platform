namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Whose an object storage is by its mark (<see cref="StorageClaim"/>).
/// </summary>
internal enum StorageHolder
{
    /// <summary>
    /// This cabinet's: its mark was renewed.
    /// </summary>
    Own,

    /// <summary>
    /// Nobody knows yet: the mark is this cabinet's from before its machine was restarted, or that of the cabinet this one is
    /// a copy of. Whether anybody renews it will tell.
    /// </summary>
    Unclear,

    /// <summary>
    /// Another cabinet's, which works now.
    /// </summary>
    Foreign,
}
