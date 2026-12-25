namespace ODC.Modules.Documents.CaseFiles.Queries.DownloadCaseArchive;

/// <summary>
/// The archive package of a case, written as it is sent.
/// </summary>
/// <param name="FileName">The name of the file.</param>
/// <param name="WriteAsync">Writes the package.</param>
public sealed record CaseArchiveDownload(string FileName, Func<Stream, CancellationToken, Task> WriteAsync);
