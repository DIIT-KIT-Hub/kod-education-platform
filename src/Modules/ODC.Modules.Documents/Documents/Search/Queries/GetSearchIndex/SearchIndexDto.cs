namespace ODC.Modules.Documents.Documents.Search.Queries.GetSearchIndex;

/// <summary>
/// How far the files of the documents the user manages are indexed, annexes counted like documents. The figures are of the
/// files as they are now.
/// </summary>
/// <param name="Indexed">The files whose text is searched.</param>
/// <param name="Pending">The files not read yet, or to be read again.</param>
/// <param name="NoText">The files without text (scans).</param>
/// <param name="Unsupported">The files of types whose text is not read.</param>
/// <param name="Failed">The files whose text could not be read.</param>
public sealed record SearchIndexDto(int Indexed, int Pending, int NoText, int Unsupported, int Failed);
