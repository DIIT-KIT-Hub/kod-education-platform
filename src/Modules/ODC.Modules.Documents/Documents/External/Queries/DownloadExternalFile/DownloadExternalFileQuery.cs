using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Queries.DownloadExternalFile;

/// <summary>
/// Opens a file of the document an invited person was asked to sign.
/// </summary>
/// <param name="Kind">Which file.</param>
[NoPermission("the invited person, once their key proved who they are; the handler checks it")]
public sealed record DownloadExternalFileQuery(ExternalFileKind Kind) : IQuery<Result<ExternalFileDto>>;
