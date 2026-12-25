using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.Documents.External.Queries.DownloadExternalFile;

/// <summary>
/// A file on its way to an invited person.
/// </summary>
/// <param name="File">The file.</param>
/// <param name="Sha256">The SHA-256 the cabinet registered.</param>
public sealed record ExternalFileDto(DownloadableFile File, string Sha256);
