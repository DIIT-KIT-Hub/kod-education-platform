namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What is wrong with the metadata of an ASiC container (<see cref="AsicMetadata"/>).
/// </summary>
internal enum AsicFault
{
    /// <summary>
    /// Nothing.
    /// </summary>
    None,

    /// <summary>
    /// A manifest cannot be read, or the new signature has none.
    /// </summary>
    Unreadable,

    /// <summary>
    /// The container holds something no signature covers.
    /// </summary>
    Foreign,
}
