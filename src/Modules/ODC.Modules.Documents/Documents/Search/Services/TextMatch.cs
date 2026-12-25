namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// A text that holds the searched words, of a file the user is shown.
/// </summary>
internal sealed class TextMatch
{
    /// <summary>Gets the document (or the annex) the text is of.</summary>
    public required Guid DocumentId { get; init; }

    /// <summary>Gets the main document of an annex, else <see langword="null"/>.</summary>
    public required Guid? PackageId { get; init; }

    /// <summary>Gets the document whose row of the register stands for it.</summary>
    public required Guid RowId { get; init; }

    /// <summary>Gets the digest of the file.</summary>
    public required string FileSha256 { get; init; }

    /// <summary>Gets the place of an annex in its package.</summary>
    public required int? Order { get; init; }

    /// <summary>Gets the registration number.</summary>
    public required string? Number { get; init; }

    /// <summary>Gets how well the text matches.</summary>
    public required float Rank { get; init; }
}
