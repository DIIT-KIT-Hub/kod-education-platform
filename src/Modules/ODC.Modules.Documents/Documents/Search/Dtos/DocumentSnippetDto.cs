namespace ODC.Modules.Documents.Documents.Search.Dtos;

/// <summary>
/// Where the searched words stand in the text of a document: plain text, never markup.
/// </summary>
/// <param name="Text">A piece or two of the text. Every match stands between the private-use characters U+E000 and U+E001,
/// which the text itself never holds.</param>
/// <param name="AnnexId">The annex the text is of, or <see langword="null"/> when it is the document's own.</param>
/// <param name="AnnexNumber">The registration number of that annex.</param>
/// <param name="IsRecognized">Whether the text was recognized in a scan, so it may hold mistakes.</param>
public sealed record DocumentSnippetDto(string Text, Guid? AnnexId = null, string? AnnexNumber = null, bool IsRecognized = false);
