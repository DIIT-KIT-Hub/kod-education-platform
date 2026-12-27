using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Capture.Queries.ReadNewFile;

/// <summary>
/// Reads the file of a new document and proposes values for its card.
/// </summary>
/// <param name="File">The file; it is not kept.</param>
/// <param name="Recognize">Whether the words of a scan are to be recognized now.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record ReadNewFileQuery(FileUpload File, bool Recognize) : IQuery<Result<CaptureDto>>;
