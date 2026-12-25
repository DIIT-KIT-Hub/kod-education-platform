namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// A stored file read again.
/// </summary>
/// <param name="Content">The content, when it was asked for and is whole.</param>
/// <param name="IsWhole">Whether it is the registered one.</param>
/// <param name="IsMissing">Whether the storage has no such file.</param>
internal sealed record CheckedFile(byte[]? Content, bool IsWhole, bool IsMissing)
{
    /// <summary>
    /// Gets a file that is not the registered one, or cannot be decrypted.
    /// </summary>
    public static CheckedFile Changed { get; } = new(null, IsWhole: false, IsMissing: false);

    /// <summary>
    /// Gets a file the storage does not have.
    /// </summary>
    public static CheckedFile Missing { get; } = new(null, IsWhole: false, IsMissing: true);
}
